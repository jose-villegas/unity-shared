# Persistence

Saves whole typed documents through one small backend that can be exchanged. **The package has no policy: it reports
what happened, and the game decides what to do about it.**

- **Backends.** An `ISaveBackend` reads, writes, deletes and lists bytes under a name. Every state has a revision, and a
  write is carried out only if the revision it follows is still the one stored. `MemoryBackend` forgets everything
  with the game.
- **Answers.** Every call returns a `Task` and a `SaveStatus`, never an exception for something that can happen to a
  player.

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.Persistence` | the interface and the backends |
| `Shared.Persistence.Testing` | for a game's tests: `FakeBackend`, and `SaveBackendContract`, the tests every backend has to pass. Only compiled where the package is listed under `testables` |
| `Shared.Persistence.Tests` | EditMode tests |
