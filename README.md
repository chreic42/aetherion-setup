# Aetherion Setup Releases

This public repository distributes the Windows x64 Aetherion playtest setup and
encrypted game package. The game source remains in the private
[`chreic42/aetherion`](https://github.com/chreic42/aetherion) repository.

## Installing and updating

Download and run `Aetherion.Setup.exe` from the latest stable release. Select an
installation directory (the default is `%LOCALAPPDATA%\Aetherion`), review the
release notes, and enter the shared playtest key. No administrator access,
GitHub account, or separate .NET runtime is required. The setup downloads and
verifies the encrypted package before installing it.

The key is visible while you type it. After a successful installation, it is
protected with Windows DPAPI for the current Windows user. Setup offers the
saved key or a replacement on later runs. Installation files are tracked
separately from user files, which are preserved during updates; files under
Godot's user data directory are not modified. Setup will refuse a nonempty
directory that it does not manage or an update that would overwrite an
untracked file.

On a new installation, setup offers a Start menu shortcut (enabled by default)
and a desktop shortcut (disabled by default). Updates keep the selected
shortcuts. Aetherion can be removed from Windows Installed Apps; uninstall
removes only installer-managed files and shortcuts, preserving user files and
Godot user data.

To start an update from the game, launch the installed setup with:

```text
Aetherion.Setup.exe --install-dir "<installation directory>" --wait-pid <game process ID>
```

The game must then exit. Setup verifies the process belongs to that
installation and waits for it (and other running instances) before replacing
files. It starts from a temporary copy so it can update itself. If an
interrupted update leaves only the `.aetherion-backup` directory, setup
restores it on the next run. If both the installation and backup exist, setup
stops for manual recovery instead of deleting either.

## Building and testing

Use the .NET 8 SDK and 7-Zip (on Windows, installed at
`%ProgramFiles%\7-Zip\7z.exe`). `global.json` selects the latest installed
.NET 8 SDK even when newer SDKs are available. The Windows executable embeds
the multi-size [setup icon](assets/aetherion-setup.ico):

```powershell
dotnet test .\tests\Aetherion.Setup.Tests\Aetherion.Setup.Tests.csproj --configuration Release
dotnet publish .\src\Aetherion.Setup\Aetherion.Setup.csproj --configuration Release --runtime win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The tests run on Windows, including shortcut and uninstall registration checks,
and also exercise a WinZip AES-256 package produced by 7-Zip.

## Publishing a playtest

1. Push a version tag to the private game repository and wait for its
   **Build and test** workflow to finish successfully. That workflow exports
   and verifies the Windows build before creating its private release.
2. In this repository, run **Actions → Publish playtest release → Run workflow**
   and enter the same version tag (for example, `v0.1.1`).
3. The workflow tests the setup on Windows, then builds the self-contained setup
   app on Linux, downloads the verified
   private game release, packages both files, and encrypts the ZIP with WinZip
   AES-256. It publishes only after validating the exact two release assets.
   Failed runs can be retried: an existing unpublished draft is refreshed and
   its package assets are replaced; published releases are never overwritten.

The public release contains `Aetherion.Setup.exe` and
`Aetherion-win-x64.zip`. Release notes include SHA-256 hashes for both assets.
The ZIP contains the game export and setup executable; the standalone setup
executable remains unencrypted.

## Repository configuration

Add these Actions secrets under **Settings → Secrets and variables → Actions**:

- `AETHERION_REPO_TOKEN`: a fine-grained token with read-only access to the
  private `chreic42/aetherion` repository, used only to download its verified
  release and notes.
- `PLAYTEST_KEY`: a cryptographically random key in the exact format
  `XXXX-XXXX-XXXX`, using `ABCDEFGHJKMNPQRSTUVWXYZ23456789`. Setup ignores
  hyphens, whitespace and case. The workflow masks and validates the key
  without printing or publishing it.

Generate a key locally with Windows PowerShell 5.1 or PowerShell 7:

```powershell
.\tools\New-PlaytestKey.ps1
```

Copy the result into the `PLAYTEST_KEY` secret and share it with playtesters
securely. Do not commit the key or include it in CI logs. This format provides
about 59.5 bits of key entropy; AES-256 encryption does not increase the
strength of the chosen key.

The workflow publishes a stable public release even though the game build is a
playtest build with developer tools enabled. Players download from public
Releases and do not need GitHub credentials.
