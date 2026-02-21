# ReplayDataExtractor

Standalone CLI for extracting requested fields from Trackmania `.Replay.Gbx` files using [GBX.NET](https://github.com/BigBang1112/gbx-net).

## What it does

- Reads a request JSON file.
- Parses a replay as `CGameCtnReplayRecord`.
- Extracts only the requested fields into structured JSON.
- Supports nested objects and list traversal (`*` wildcard), including replay ghosts.

## Build and run

```powershell
# Build
dotnet build

# Run with request file
.\bin\Debug\net8.0\ReplayDataExtractor.exe .\examples\request-selection.json
```

Or run via `dotnet`:

```powershell
dotnet run -- .\examples\request-selection.json
```

## Request JSON

Required fields:

- `replayFile`: path to `.Replay.Gbx`
- One of:
  - `selection`: projection object
  - `paths`: array of dot/bracket paths (auto-converted to `selection`)

Optional fields:

- `outputFile`: write output JSON to this file
- `includeNulls` (default `true`)
- `prettyPrint` (default `true`)
- `maxDepth` (default `20`)
- `maxCollectionItems` (default `100000`)

### Selection syntax

- Use object keys as property names.
- Use `true` at a leaf to include the full value.
- Use `"*"` to map all items in a list/array.
- Use numeric keys like `"0"` (or path style `[0]`) for specific list items.
- Special key `"$type": true` adds runtime type metadata.

### Example selection request

```json
{
  "replayFile": "C:/Trackmania/Replays/MyRun.Replay.Gbx",
  "outputFile": "C:/Trackmania/Replays/MyRun.extracted.json",
  "selection": {
    "$type": true,
    "Time": true,
    "PlayerLogin": true,
    "PlayerNickname": true,
    "MapInfo": true,
    "Ghosts": {
      "*": true
    }
  }
}
```

### Example paths request

```json
{
  "replayFile": "C:/Trackmania/Replays/MyRun.Replay.Gbx",
  "paths": [
    "Time",
    "PlayerLogin",
    "PlayerNickname",
    "MapInfo",
    "Ghosts[*]",
    "Ghosts[0]"
  ]
}
```

## Standalone EXE publish

From repo root:

```powershell
.\publish-standalone.ps1
```

This creates a self-contained single-file exe under:

- `dist\win-x64\ReplayDataExtractor.exe`

You can change runtime/config:

```powershell
.\publish-standalone.ps1 -Runtime win-x64 -Configuration Release
```

## License

This project uses `GBX.NET` (MIT) and `GBX.NET.LZO` (GPL-3.0-or-later).

Because `GBX.NET.LZO` is included for compressed replay support, this project and distributed binaries must comply with GNU GPL v3 (or later).

- Full license text: `LICENSE`
- Dependency license details: `THIRD_PARTY_LICENSES.md`

