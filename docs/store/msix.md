# Publishing HyperShot in the Microsoft Store (MSIX)

The Store version is an MSIX package built by the Installer workflow next to the setup file. The package is
not signed: Microsoft signs it when it passes certification, so no code-signing certificate is needed.

## Once: reserve the app and tell the build its identity

1. Open [Partner Center](https://partner.microsoft.com/dashboard/apps-and-games/overview) with a developer
   account (free for individuals) → **Apps and games → New product → MSIX or PWA app** → reserve the name
   **HyperShot OCR** ("HyperShot" is taken in the Store). The package shows this name in Start and in
   Task Manager; the program itself stays HyperShot.
2. In the new product: **Product management → Product identity**. Copy three values:
   `Package/Identity/Name` (like `12345YourName.HyperShot`), `Package/Identity/Publisher` (like
   `CN=1A2B3C4D-…`) and `Package/Properties/PublisherDisplayName`.
3. In GitHub: repository **Settings → Secrets and variables → Actions → Variables → New repository variable**,
   three variables with those values: `MSIX_IDENTITY_NAME`, `MSIX_PUBLISHER`, `MSIX_PUBLISHER_NAME`.
   They are not secret. Without them the workflow builds a test package (`CN=HyperShot Dev`) that the Store
   rejects.

## Every release

1. **Actions → Installer → Run workflow** with a new version (for example `1.0.0`; each Store upload needs a
   higher version than the last one). The release gets `HyperShot-Setup-1.0.0.exe` and `HyperShot-1.0.0.msix`.
2. Partner Center → HyperShot → **Start your submission** (or **Update** for later versions):
   - **Pricing and availability:** markets, price (Free), visibility.
   - **Properties:** category *Productivity*; privacy policy URL (required, see `listing.md`); under
     *Product declarations* nothing special. The package uses the `runFullTrust` capability: in the
     justification box write that HyperShot is a desktop tray app that captures the screen and registers
     global hotkeys.
   - **Age ratings:** fill the questionnaire (no user content sharing, no purchases) → 3+ / Everyone.
   - **Packages:** drag `HyperShot-<version>.msix` in. Partner Center checks that its Name and Publisher match
     the reserved identity.
   - **Store listings:** add the 14 languages and paste the texts from [listing.md](listing.md); screenshots
     from `screenshots/en` (and `screenshots/ru` for Russian). Each language that the package declares must
     have a listing; all 14 are in `listing.md`.
3. **Submit to the Store.** Certification usually takes from a few hours to three working days.

## What is different in the Store version

- Settings are kept in the package folder
  (`%LOCALAPPDATA%\Packages\<package family>\LocalState\settings.ini`); the "Open settings.ini" link in
  Settings opens that file. On its first start the Store version copies `%APPDATA%\HyperShot\settings.ini` from
  an installer version, if there is one.
- "Start with Windows" uses the package's startup task. If the user turns HyperShot off in Task Manager →
  Startup apps, only they can turn it back on there; HyperShot says so.
- Updates come from the Store. The installer version and the Store version can be installed side by side, but
  both catch the same hotkeys, so keep one.

## Local test install

The package installs only when it is signed with a certificate the PC trusts. The workflow's *Smoke test the
MSIX package* step shows the commands: a self-signed code-signing certificate with the same subject as the
package's Publisher, put into *Local Machine → Trusted People*, then `signtool sign` and `Add-AppxPackage`.
