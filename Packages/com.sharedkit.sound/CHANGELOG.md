# Changelog

## 0.2.0

- Needs `com.sharedkit.base` 0.1.0, which a project has to list itself.
- Warnings go through `PackageLog.Write`, the one hook for all packages, and no longer through `SoundLog.Warn`, which is
  gone. A project that set it sets `PackageLog.Write` instead. In the console they look as before.
