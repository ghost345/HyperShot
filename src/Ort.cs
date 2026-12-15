using System;
using System.IO;
using System.Runtime.InteropServices;

namespace HyperShot
{
    /// <summary>
    /// Minimal binding to the ONNX Runtime C API (onnxruntime.dll), just what PaddleOCR needs:
    /// sessions from model bytes, float tensors in, float tensors out. The OrtApi table is a list of function
    /// pointers whose order is fixed by ONNX Runtime (new functions are only appended), indices below are taken
    /// from onnxruntime_c_api.h (API version 20, ONNX Runtime 1.20).
    /// </summary>
    internal static class Ort
    {
        private const uint ApiVersion = 20;

        private const int I_GetErrorMessage = 2;
        private const int I_CreateEnv = 3;
        private const int I_CreateSessionFromArray = 8;
        private const int I_Run = 9;
        private const int I_CreateSessionOptions = 10;
        private const int I_SetSessionGraphOptimizationLevel = 23;
        private const int I_SetIntraOpNumThreads = 24;
        private const int I_SessionGetInputName = 36;
        private const int I_SessionGetOutputName = 37;
        private const int I_CreateTensorWithDataAsOrtValue = 49;
        private const int I_GetTensorMutableData = 51;
        private const int I_GetDimensionsCount = 61;
        private const int I_GetDimensions = 62;
        private const int I_GetTensorTypeAndShape = 65;
        private const int I_CreateCpuMemoryInfo = 69;
        private const int I_AllocatorFree = 76;
        private const int I_GetAllocatorWithDefaultOptions = 78;
        private const int I_ReleaseEnv = 92;
        private const int I_ReleaseStatus = 93;
        private const int I_ReleaseMemoryInfo = 94;
        private const int I_ReleaseSession = 95;
        private const int I_ReleaseValue = 96;
        private const int I_ReleaseTensorTypeAndShapeInfo = 99;
        private const int I_ReleaseSessionOptions = 100;

        [DllImport("onnxruntime", CallingConvention = CallingConvention.Winapi)]
        private static extern IntPtr OrtGetApiBase();

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryW(string path);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetApiFn(uint version);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetVersionStringFn();
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetErrorMessageFn(IntPtr status);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void ReleaseFn(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr CreateEnvFn(int level, [MarshalAs(UnmanagedType.LPStr)] string logid, out IntPtr env);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr CreateSessionOptionsFn(out IntPtr options);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr SetIntFn(IntPtr options, int value);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr CreateSessionFromArrayFn(IntPtr env, IntPtr data, UIntPtr length, IntPtr options, out IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetNameFn(IntPtr session, UIntPtr index, IntPtr allocator, out IntPtr name);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetAllocatorFn(out IntPtr allocator);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr AllocatorFreeFn(IntPtr allocator, IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr CreateCpuMemoryInfoFn(int type, int memType, out IntPtr info);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr CreateTensorFn(IntPtr info, IntPtr data, UIntPtr byteLength, [In] long[] shape, UIntPtr shapeLength, int elementType, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr RunFn(IntPtr session, IntPtr runOptions, [In] IntPtr[] inputNames, [In] IntPtr[] inputs, UIntPtr inputCount, [In] IntPtr[] outputNames, UIntPtr outputCount, [In, Out] IntPtr[] outputs);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetDataFn(IntPtr value, out IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetTypeAndShapeFn(IntPtr value, out IntPtr info);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetDimCountFn(IntPtr info, out UIntPtr count);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetDimsFn(IntPtr info, [Out] long[] dims, UIntPtr length);

        private static readonly object sync = new object();
        private static bool initialised;
        private static string initError;
        private static IntPtr env, cpuInfo, allocator;
        public static string Version = "";

        private static GetErrorMessageFn getErrorMessage;
        private static ReleaseFn releaseStatus, releaseSession, releaseValue, releaseTypeInfo, releaseOptions, releaseEnv, releaseMemoryInfo;
        private static CreateSessionOptionsFn createSessionOptions;
        private static SetIntFn setOptLevel, setIntraThreads;
        private static CreateSessionFromArrayFn createSession;
        private static GetNameFn getInputName, getOutputName;
        private static AllocatorFreeFn allocatorFree;
        private static CreateTensorFn createTensor;
        private static RunFn run;
        private static GetDataFn getData;
        private static GetTypeAndShapeFn getTypeAndShape;
        private static GetDimCountFn getDimCount;
        private static GetDimsFn getDims;

        private static T Fn<T>(IntPtr api, int index) where T : class
        {
            IntPtr p = Marshal.ReadIntPtr(api, index * IntPtr.Size);
            if (p == IntPtr.Zero) throw new InvalidOperationException("ONNX Runtime: function #" + index + " is missing");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        private static bool IsWindows
        {
            get { return Environment.OSVersion.Platform == PlatformID.Win32NT; }
        }

        /// <summary>Loads onnxruntime.dll from the given folder (Windows) and binds the API. Safe to call many times.</summary>
        public static bool Init(string dllFolder, out string error)
        {
            lock (sync)
            {
                if (initialised) { error = initError; return initError == null; }
                initialised = true;
                try
                {
                    if (IsWindows)
                    {
                        string dll = Path.Combine(dllFolder, "onnxruntime.dll");
                        if (!File.Exists(dll)) throw new FileNotFoundException(L.T("onnxruntime.dll was not found next to HyperShot.exe — reinstall HyperShot (or run build.bat again if you built it yourself).", "onnxruntime.dll не найден рядом с HyperShot.exe — переустановите HyperShot (или запустите build.bat ещё раз, если собирали сами)."));
                        // load our copy explicitly so a different onnxruntime.dll elsewhere on the system is never picked up
                        if (LoadLibraryW(dll) == IntPtr.Zero)
                        {
                            int code = Marshal.GetLastWin32Error();
                            if (code == 126)
                                throw new DllNotFoundException(L.T("onnxruntime.dll did not load: Microsoft Visual C++ Redistributable 2015–2022 (x64) is missing. Install it from Microsoft (aka.ms/vs/17/release/vc_redist.x64.exe).", "onnxruntime.dll не загрузился: нет Microsoft Visual C++ Redistributable 2015–2022 (x64). Установите его с сайта Microsoft (aka.ms/vs/17/release/vc_redist.x64.exe)."));
                            throw new DllNotFoundException(L.T("Could not load ", "Не удалось загрузить ") + dll + L.T(" (code ", " (код ") + code + ")");
                        }
                    }
                    IntPtr apiBase = OrtGetApiBase();
                    GetApiFn getApi = (GetApiFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(apiBase, 0), typeof(GetApiFn));
                    GetVersionStringFn getVersion = (GetVersionStringFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(apiBase, IntPtr.Size), typeof(GetVersionStringFn));
                    Version = Marshal.PtrToStringAnsi(getVersion());
                    IntPtr api = getApi(ApiVersion);
                    if (api == IntPtr.Zero) throw new InvalidOperationException("ONNX Runtime " + Version + L.T(" is too old (1.20+ needed)", " слишком старый (нужен 1.20+)"));

                    getErrorMessage = Fn<GetErrorMessageFn>(api, I_GetErrorMessage);
                    releaseStatus = Fn<ReleaseFn>(api, I_ReleaseStatus);
                    releaseSession = Fn<ReleaseFn>(api, I_ReleaseSession);
                    releaseValue = Fn<ReleaseFn>(api, I_ReleaseValue);
                    releaseTypeInfo = Fn<ReleaseFn>(api, I_ReleaseTensorTypeAndShapeInfo);
                    releaseOptions = Fn<ReleaseFn>(api, I_ReleaseSessionOptions);
                    releaseEnv = Fn<ReleaseFn>(api, I_ReleaseEnv);
                    releaseMemoryInfo = Fn<ReleaseFn>(api, I_ReleaseMemoryInfo);
                    createSessionOptions = Fn<CreateSessionOptionsFn>(api, I_CreateSessionOptions);
                    setOptLevel = Fn<SetIntFn>(api, I_SetSessionGraphOptimizationLevel);
                    setIntraThreads = Fn<SetIntFn>(api, I_SetIntraOpNumThreads);
                    createSession = Fn<CreateSessionFromArrayFn>(api, I_CreateSessionFromArray);
                    getInputName = Fn<GetNameFn>(api, I_SessionGetInputName);
                    getOutputName = Fn<GetNameFn>(api, I_SessionGetOutputName);
                    allocatorFree = Fn<AllocatorFreeFn>(api, I_AllocatorFree);
                    createTensor = Fn<CreateTensorFn>(api, I_CreateTensorWithDataAsOrtValue);
                    run = Fn<RunFn>(api, I_Run);
                    getData = Fn<GetDataFn>(api, I_GetTensorMutableData);
                    getTypeAndShape = Fn<GetTypeAndShapeFn>(api, I_GetTensorTypeAndShape);
                    getDimCount = Fn<GetDimCountFn>(api, I_GetDimensionsCount);
                    getDims = Fn<GetDimsFn>(api, I_GetDimensions);

                    Check(Fn<CreateEnvFn>(api, I_CreateEnv)(3 /* ORT_LOGGING_LEVEL_ERROR */, "HyperShot", out env));
                    Check(Fn<CreateCpuMemoryInfoFn>(api, I_CreateCpuMemoryInfo)(1 /* OrtArenaAllocator */, 0 /* OrtMemTypeDefault */, out cpuInfo));
                    Check(Fn<GetAllocatorFn>(api, I_GetAllocatorWithDefaultOptions)(out allocator));
                    error = null;
                    return true;
                }
                catch (Exception ex)
                {
                    initError = ex.Message;
                    error = initError;
                    return false;
                }
            }
        }

        private static void Check(IntPtr status)
        {
            if (status == IntPtr.Zero) return;
            string msg = Marshal.PtrToStringAnsi(getErrorMessage(status));
            releaseStatus(status);
            throw new InvalidOperationException("ONNX Runtime: " + msg);
        }

        /// <summary>One loaded model with a single float input and a single float output.</summary>
        internal sealed class Session : IDisposable
        {
            private IntPtr handle;
            private IntPtr inputName, outputName;

            public Session(string modelPath)
            {
                byte[] model = File.ReadAllBytes(modelPath);
                IntPtr options;
                Check(createSessionOptions(out options));
                GCHandle pin = GCHandle.Alloc(model, GCHandleType.Pinned);
                try
                {
                    Check(setOptLevel(options, 99 /* ORT_ENABLE_ALL */));
                    Check(setIntraThreads(options, Math.Max(1, Math.Min(8, Environment.ProcessorCount))));
                    Check(createSession(env, pin.AddrOfPinnedObject(), new UIntPtr((uint)model.Length), options, out handle));
                }
                finally
                {
                    pin.Free();
                    releaseOptions(options);
                }
                Check(getInputName(handle, UIntPtr.Zero, allocator, out inputName));
                Check(getOutputName(handle, UIntPtr.Zero, allocator, out outputName));
            }

            /// <summary>Runs the model. ONNX Runtime sessions are thread-safe.</summary>
            public float[] Run(float[] input, long[] shape, out long[] outShape)
            {
                GCHandle pin = GCHandle.Alloc(input, GCHandleType.Pinned);
                IntPtr inValue = IntPtr.Zero;
                IntPtr[] outputs = new IntPtr[1];
                try
                {
                    Check(createTensor(cpuInfo, pin.AddrOfPinnedObject(), new UIntPtr((ulong)input.Length * 4), shape,
                        new UIntPtr((uint)shape.Length), 1 /* ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT */, out inValue));
                    Check(run(handle, IntPtr.Zero, new IntPtr[] { inputName }, new IntPtr[] { inValue }, new UIntPtr(1),
                        new IntPtr[] { outputName }, new UIntPtr(1), outputs));

                    IntPtr info;
                    Check(getTypeAndShape(outputs[0], out info));
                    try
                    {
                        UIntPtr n;
                        Check(getDimCount(info, out n));
                        outShape = new long[(int)n.ToUInt32()];
                        Check(getDims(info, outShape, n));
                    }
                    finally
                    {
                        releaseTypeInfo(info);
                    }
                    long count = 1;
                    foreach (long d in outShape) count *= d;
                    float[] result = new float[count];
                    IntPtr data;
                    Check(getData(outputs[0], out data));
                    Marshal.Copy(data, result, 0, (int)count);
                    return result;
                }
                finally
                {
                    if (outputs[0] != IntPtr.Zero) releaseValue(outputs[0]);
                    if (inValue != IntPtr.Zero) releaseValue(inValue);
                    pin.Free();
                }
            }

            public void Dispose()
            {
                if (handle == IntPtr.Zero) return;
                if (inputName != IntPtr.Zero) allocatorFree(allocator, inputName);
                if (outputName != IntPtr.Zero) allocatorFree(allocator, outputName);
                releaseSession(handle);
                handle = IntPtr.Zero;
            }
        }
    }
}
