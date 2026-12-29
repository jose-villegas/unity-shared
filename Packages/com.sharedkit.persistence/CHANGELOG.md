# Changelog

## 0.2.0

- `LoadOnWorkerAsync` and `ListOnWorkerAsync` read saves on the device without holding up the main thread. A game's own
  `ISaves` or `ISaveDocument` has to add them; backends stay as they are.

## 0.1.0

The first version.

- Whole typed documents with versions, over a backend that can be exchanged: files, PlayerPrefs, memory, or one of the
  game's own, such as a server.
- Every call can wait and can be answered with no. Nothing the game hasn't seen is replaced.
- Unreadable saves are kept and can be set aside.
- Settings under keys, which also read what an earlier build left in PlayerPrefs.
- A guard that keeps tests away from the real saves, a backend for a game's tests and the tests every backend has to pass.
