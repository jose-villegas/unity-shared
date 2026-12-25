# Base

Small parts that other packages build on. Each subject has an assembly of its own, so a package takes only what it needs.
So far there is one: logging.

## Logging

A package names itself once and logs under that name. A project sets one hook for all packages.

- **By default** a line goes to the Unity console as `[package] message`, as a message, a warning or an error.
- **`PackageLog.Write`** sends every line elsewhere: it gets the package's name, the `LogType` and the message. It may be
  set at any time, also after the packages have made their logs. Null drops everything.
- **Putting the default back.** A project that wants to do so keeps the earlier value of `Write` before it sets its own.
  A hook that also calls the earlier value adds itself once more at every start when the Editor doesn't reload the
  domain, unless the project puts the earlier value back when Play Mode ends.
- **No circles.** A hook that itself logs through a `PackageLog` calls itself without end.
- **Threads.** The hook is called on the thread that logs, which need not be the main one.
- **Exceptions.** What the hook throws reaches the code that logs.
- **Play Mode.** The hook stays set between Play Modes when the Editor doesn't reload the domain.
- **Release builds** write every level too, `Info` included, unless the hook drops it. A caller builds its text even when
  `Write` is null.
- **Burst.** It is not for Burst code.

In a package, whose assembly references `Shared.Logging`:

```csharp
internal static class SoundLog
{
    internal static readonly PackageLog Log = new("Sound");
}

SoundLog.Log.Warn("The clip couldn't be loaded, so it is silent.");
```

In a project that has a logger of its own:

```csharp
PackageLog.Write = (package, type, message) => MyLogger.Write(package, type, message);
```

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.Logging` | `PackageLog` |
| `Shared.Base.Tests` | EditMode tests |

## Using it from another package

Unity doesn't fetch a Git package for another package. A project that uses a package built on this one lists both in its
`Packages/manifest.json`.
