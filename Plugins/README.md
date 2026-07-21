# SwiftSweep plugin SDK

Code plugins implement `SwiftSweep.Plugins.ISwiftSweepPlugin` and are placed in either the application `Plugins` folder or `%LOCALAPPDATA%\SwiftSweep\Plugins`.

Security rules:

- Plugin DLLs must have a trusted Authenticode signature.
- Unsigned or invalidly signed assemblies are listed but never loaded.
- Cleanup paths and wildcard patterns are validated again by the host.
- Community cleanup rules should normally use the safer data-only JSON definition format instead of executable plugins.
