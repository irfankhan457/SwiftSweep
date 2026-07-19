# SwiftSweep

SwiftSweep is a focused Windows cleanup MVP: analyze known temporary and developer-cache locations, review the results, select what to remove, and see a before/after report.

Phase 2 adds reversible startup management, lightweight live resource monitoring, installed-application inventory, official uninstaller launching, and safe scheduled cleanup.

Phase 3 adds transactional cross-drive relocation with persistent recovery records, quarantined source backups, verified rollback/finalize actions, Docker/WSL/Unity storage discovery, and evidence-based performance diagnostics.

Phase 4 adds a trusted plugin boundary, validated data-only community cleanup definitions, automatic maintenance policies, a signed-update verification pipeline, a standalone installer, and a white/black light theme.

## Phase 1 features

- One-click system analysis
- Selectable cleanup results
- Safe temporary-file locations
- Developer cache scanner for npm, Maven, Gradle, NuGet, pip, VS Code, and JetBrains
- Locked-file skipping
- Reparse-point protection
- Before/after C: free-space report
- Administrator elevation only when a selected location requires it

### Protected cleanup policy

- Analysis reports only files old enough to satisfy each location's age policy; recent files are not counted or deleted.
- Windows Temp is unchecked by default and uses a seven-day age gate. User Temp uses a two-day gate; built-in crash/shader caches use three days.
- Cleanup revalidates every path against an exact built-in allowlist or a restricted cache/log definition policy immediately before deletion.
- Personal folders, application settings, browser/profile data, credentials, passwords, cookies, logins, tokens, wallets, keys, database files, links/junctions, encrypted files, system files, read-only files, and locked files are skipped or blocked.
- Administrator cleanup runs only the fixed built-in Windows Temp job. The main window remains open and its analysis results are refreshed after the elevated helper exits.
- Developer caches and community/plugin definitions remain unchecked by default. External elevated cleanup rules are rejected.

## Phase 2 features

- Reversible Registry and Startup-folder manager
- Live CPU, memory, C: free-space, process count, and top-process view
- Searchable application inventory with official uninstaller launching
- Daily or weekly Windows Task Scheduler integration
- Headless `--scheduled-cleanup` mode that excludes developer and administrator-only caches

## Phase 3 features

- Cross-drive copy, file-count/byte verification, compatibility junction, and persistent transaction journal
- Explicit finalize; the original source backup remains quarantined until then
- Rollback that synchronizes post-relocation changes back to the original path
- Separate deletion of a rolled-back destination quarantine
- Docker Desktop, WSL distribution, and Unity Editor storage discovery
- Protected Unity paths allowed only through a prepared integration and Administrator session
- WSL uses a managed-command recommendation instead of unsafe generic folder moves
- CPU, memory, system-drive, startup-load, temporary-file, and top-process diagnostics

## Phase 4 features

- Authenticode-trusted DLL plugin discovery; unsigned plugins are displayed but blocked
- `ISwiftSweepPlugin` contract for cleanup items and diagnostic findings
- Schema-versioned community JSON definitions with strict path/pattern validation
- Community rules are unchecked by default; arbitrary Windows and Program Files paths are rejected
- Daily/weekly automatic maintenance with safe built-ins, optional auto-safe community rules, and retained logs
- HTTPS update manifests, SHA-256 verification, and trusted Authenticode publisher verification
- Standalone all-users installer with embedded payload, Start Menu shortcut, and uninstall registration
- Production signing scripts using Windows SDK `signtool.exe` and RFC3161 timestamps
- White/off-white surfaces, black text, and soft green actions

## Installer and signing

The Release 1 setup is a branded wizard with Welcome, installation options, progress, and Finish screens. It installs the app for all users, creates a Start Menu shortcut, optionally creates a Desktop shortcut, registers a matching uninstaller, and uses the embedded multi-resolution `SW` icon throughout Windows.

Build the unsigned development installer:

```powershell
& .\build-installer.bat
```

Output: `Installer\bin\Release\SwiftSweep-Release-1-Setup.exe`.

For production, import a real code-signing certificate with a private key into the current user's certificate store, then run:

```powershell
.\sign-release.ps1 -CertificateThumbprint 'YOUR_CERTIFICATE_THUMBPRINT'
```

The script builds and signs the app, embeds that signed app, signs the installer, and verifies both signatures. `make-update-manifest.ps1` refuses to create release metadata for an untrusted installer. No certificate or private key is committed to this project.

## Extension locations

- Code plugins: `%LOCALAPPDATA%\SwiftSweep\Plugins`
- Community definitions: `%LOCALAPPDATA%\SwiftSweep\CommunityDefinitions`
- Maintenance settings and logs: `%LOCALAPPDATA%\SwiftSweep`

Developer caches are not selected by default because cleaning them forces tools to download or rebuild dependencies.

## Build

Run `build-release.bat`, or use the compiler command directly:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" SwiftSweep.csproj /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU "/p:CscToolPath=C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn"
```

The executable is generated at `bin\Release\SwiftSweep.exe`.
