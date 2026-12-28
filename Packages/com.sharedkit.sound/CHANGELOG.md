# Changelog

## 0.2.0

- Needs `com.sharedkit.base` 0.1.0, which a project has to list itself.
- Warnings go through `PackageLog.Write`, the one hook for all packages, and no longer through `SoundLog.Warn`, which is
  gone. A project that set it sets `PackageLog.Write` instead, which takes `(package, type, message)`. In the console
  they look as before.
- Null silences every package that uses `PackageLog`. To silence only this one, the hook skips the lines whose package is
  `"Sound"`.
- Code in an assembly of its own needs a reference to `Shared.Logging` to set the hook.
