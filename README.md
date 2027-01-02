<div align="center">

<img src="logo/stemline-banner.png" alt="Stemline" width="420">

<img src="logo/se-256.png" alt="Stemline logo" width="96" height="96">

# Stemline

© 2027-2028 QuityRolled

**Independent open-source vocal separation app — Windows and Linux, built with .NET 8 and Avalonia.**
[![Release](https://img.shields.io/github/v/release/Phontonics/Stemline?label=release&color=3FA9FF&style=flat-square)](https://github.com/Phontonics/Stemline/releases)
[![Licence](https://img.shields.io/badge/licence-MIT-0e1320?style=flat-square)](LICENSE)
[![Build](https://img.shields.io/github/actions/workflow/status/Phontonics/Stemline/build.yml?branch=main&style=flat-square)](https://github.com/Phontonics/Stemline/actions/workflows/build.yml)
[![Platforms](https://img.shields.io/badge/platforms-Windows%20x64%20%7C%20Linux%20x64-3EE08F?style=flat-square)](#download)
![.NET](https://img.shields.io/badge/.NET-8.0-3FA9FF?style=flat-square)
[![Türkçe](https://img.shields.io/badge/README-T%C3%BCrk%C3%A7e-3FA9FF?style=flat-square)](README.tr.md)

[Download](#download) · [Features](#features) · [Changelog](CHANGELOG.md)

</div>

## Overview
Stemline is an independent vocal separation app. It is a free, open-source desktop app for people who split songs into vocals, instrumental and other stems. You build chains from MVSep's live model catalogue, save them as presets or graph presets, and run them from quick slots. It runs on Windows x64 and Linux x64, uses your own MVSep API key, and needs no .NET install. The source is open under the MIT licence.

## Features

### Separation
- Build custom vocal-separation chains from the MVSep API. Pick any model from MVSep's live catalogue (currently 141 models, grouped by category) and set each model's add_opt options.
- The default **Standard vocal chain** is Demucs4 HT → DeEffect → Clean Vocals. Step 1 is the input separation; each later step takes the previous step's output as its input.
- Add songs with **Add songs**, drag files onto the window or paste a file path. Supported: MP3, WAV, FLAC, OGG, WEBM, M4A, AAC, MP4.
- Songs run one after another with progress and the raw log. If a job stops, **Resume** skips finished steps and continues the unfinished MVSep job.
- Choose the server (default Global is automatic routing), request timeout and output folder in Settings. The model list is cached and falls back to a built-in list when the network fails.

### Presets
- **Preset maker:** add steps in order. Each step is a model, its add_opt options and an output format (WAV 16-bit or FLAC 16-bit). Save, rename, copy, delete, reorder and save as new.
- **Quick slots 1–9:** click an empty slot to assign the selected preset. Click a filled slot to select that preset and start the queue.
- Presets and slots are stored in `%APPDATA%\Stemline\presets.json`.
- Presets are exchanged as MVSep graph JSON files. Stemline imports and exports the same format as MVSep's web preset editor, and also accepts MVSep `preset_id` links. Older `stemline-preset` step files still import.

### Graph editor
- Every graph preset and every linear preset has an **Edit** button that opens the visual node editor. It reads and writes MVSep graph v1 JSON, so **Export JSON** opens in MVSep's editor and in Stemline again.
- Node types: `input`, `algorithm`, `ensemble` and `output`. Parallel branches run in dependency order; an `ensemble` node mixes its inputs sample by sample as a weighted average into a 16-bit WAV.
- Canvas with dotted grid, zoom, pan, drag-move, selection box, add nodes, connect ports, Delete, undo/redo, copy/paste. A node with an error shows a red strip and the graph cannot be saved or run.
- MVSep `preset_id` presets stay read-only because their definition is stored on MVSep.

### Output
- Every song gets its own folder under the output root. Intermediate step files stay in `temps\` as `NN - <model>.<ext>`; final `Vocal` and `Instrumental` files sit in the song folder.
- Graph presets write each `output` node as `<label>.<ext>` (for example `vocals.wav`).
- A second song with the same name gets `(2)`, `(3)`…; existing folders are never overwritten.
- **Settings → Delete temps folder after a successful run** removes `temps\` after a successful job. It is off by default.
- Legacy flat outputs from older versions are left untouched.

### Updates
- Stemline has its own updater. It reads GitHub Releases (`Phontonics/Stemline`) and the SHA256 checksum, checks once a day silently, and asks before it downloads or installs an update.
- **Settings → Updates** has the automatic check toggle, **Check now** and the current version. Downloads start only after you choose **Update now**; **Restart** then applies the update.
- Installers: a Rust/egui setup wizard for Windows (`stemline-setup.exe`) and Linux (`install.sh` and `.deb`). It has English/Türkçe language choice, a target folder, shortcuts and **Launch Stemline after install**.

## Download

Get builds from [GitHub Releases](https://github.com/Phontonics/Stemline/releases/latest). Each release provides both desktop packages:

| Platform | Package | Start |
| --- | --- | --- |
| Windows x64 (installer) | `stemline-setup.exe` | Run the wizard. Choose English or Türkçe, the install folder, shortcuts and whether to launch Stemline. No .NET install is needed. |
| Windows x64 (portable) | `Stemline-win-x64.zip` | Unpack the zip and run `Stemline.exe`. |
| Linux x64 (installer) | `Stemline-linux-x64.tar.gz` | Unpack the archive and run `./Stemline-linux-x64/install.sh`. |
| Linux x64 (.deb) | `Stemline-linux-amd64.deb` | Install with `sudo apt install ./Stemline-linux-amd64.deb`. |

All required files are inside the package. You do not need to install .NET.
The installers are unsigned, so Windows SmartScreen may show a warning. Choose **More info → Run anyway**.
MVSep models run on the MVSep service with your own API key and credits.

## First steps

1. Get an API key from <https://mvsep.com/en/user-api>. Set it as the `MVSEP_API_KEY` environment variable (recommended) or paste it in **Settings → MVSep API key**. Use **Test connection** to verify it.
2. Add songs with **Add songs**, or drag audio files onto the window.
3. Choose a preset in the **PRESET** list, or create your own in **Presets**. The default **Standard vocal chain** is Demucs4 HT → DeEffect → Clean Vocals.
4. Press **Start separation**. If a job stops, **Resume** skips finished steps and continues the unfinished MVSep job.

See [docs/SETUP.md](docs/SETUP.md) for the full installation and usage guide.

## API key safety

- The key is read from the `MVSEP_API_KEY` environment variable when it is set. In that mode the key field is locked and the key is never written to a file.
- If no environment variable is set, the key is saved in `%APPDATA%\Stemline\settings.json`, encrypted with Windows DPAPI (current user).
- The key is never written to logs, presets or exported files. Never put a key value in a file, a command line or a repository.

## Presets

- **Live model catalogue:** the app loads all models from `GET https://mvsep.com/api/app/algorithms?scopes=single_upload,no_upload,matchering_upload` (no token needed, currently 141 models). Models are grouped (Vocal / Instrumental, Multi-stem, Ensemble, Cleanup / Effects, Drums, Bass & Synth, MIDI, Restoration / Upscale, Experimental / Misc, Speech / ASR / TTS, Old models, Other). The add_opt1/2/3+ fields of a model become dropdowns (or a text box when the field has no fixed options). The list is cached in `%LOCALAPPDATA%\Stemline\models-cache.json`; if the live request fails, the app falls back to the cache, and then to a short built-in list, and shows the status in the preset editor.
- **Preset maker:** add steps in order. Each step is model + add_opt options + output format (`WAV 16-bit` = 1 or `FLAC 16-bit` = 2). Save with a name. Step 1 is the input separation; each later step takes the previous step's output as its input.
- **Quick slots 1–9:** click an empty slot to assign the selected preset. Click a filled slot to select that preset and start the queue (or, if the list is empty, to select it and show a hint).
- **Manage presets:** copy, delete, reorder (move up/down), rename (edit the name and use **Save changes**), **Save as new**, and assign to a slot. Presets and slots are stored in `%APPDATA%\Stemline\presets.json`.
- **Preset files (MVSep graph JSON):** **Export JSON** writes the same graph format that MVSep's web preset editor exports, so the file can be imported back into Stemline or into MVSep (and MVSep graphs can be imported here):

  ```json
  {
    "name": "My chain",
    "graph": {
      "version": 1,
      "nodes": {
        "n0": { "type": "input", "pos": [40, 300], "params": {} },
        "n1": { "type": "algorithm", "pos": [320, 80], "params": { "render_id": 20, "options": { "model_type": "0" } } },
        "n2": { "type": "algorithm", "pos": [320, 300], "params": { "render_id": 138, "options": [] } },
        "n3": { "type": "ensemble", "pos": [680, 180], "params": { "inputs": 2, "weights": "1 1", "mode": "avg_wave" } },
        "n4": { "type": "output", "pos": [960, 180], "params": { "label": "vocals" } }
      },
      "edges": [
        { "from": ["n0", "out"], "to": ["n1", "in"] },
        { "from": ["n1", "vocals"], "to": ["n2", "in"] },
        { "from": ["n2", "vocals"], "to": ["n3", "in1"] },
        { "from": ["n1", "instrum"], "to": ["n3", "in2"] },
        { "from": ["n3", "out"], "to": ["n4", "in"] }
      ]
    }
  }
  ```

  A linear Stemline chain is exported as an equivalent graph (input → algorithm steps → `Vocal` / `Instrumental` outputs). FLAC steps keep `output_format: 2` in the algorithm params. `pos` is editor layout only. Importing the exported file gives an equivalent graph (round-trip). Older Stemline `stemline-preset` step files are still accepted on import. Broken or incomplete files show a clear error: invalid JSON, unknown node type, missing input/output, missing or invalid port, duplicate connection, weights/mode errors, cycles, or invalid output label.

### Graph presets (parallel branches and ensembles)

- Import an MVSep graph JSON exported from the MVSep web preset editor (`{ "name": "...", "graph": { "version": 1, "nodes": {...}, "edges": [...] } }`).
- Node types: `input` (source, output port `out`), `algorithm` (`params.render_id` = MVSep `sep_type`, `params.options` object or `[]`; options use MVSep server keys such as `model_type`, mapped to `add_opt1…` for the API), `ensemble` (`inputs`, space-separated `weights`, `mode: avg_wave`; inputs `in1…inN`, output `out`), `output` (`label`; input `in`).
- Parallel branches run in dependency order; an `ensemble` node mixes its inputs sample by sample as a weighted average (`avg_wave`) into a 16-bit WAV. Ensemble inputs must be WAV (16/24/32-bit PCM or 32-bit float) with the same sample rate, channels and length; FLAC inputs are not supported for ensemble.
- Every `output` node is saved in the song folder under its `label` (for example `vocals.wav`, `instrumental.wav`); the extension follows the source file (`.wav` or `.flac`).
- In the preset list every graph preset and every linear preset has an **Edit** button. It opens the visual graph editor (see below). MVSep `preset_id` presets stay read-only because their definition is stored on MVSep.

### Visual graph editor

Click **Edit** on a preset to open the node editor. It reads and writes the same MVSep graph v1 JSON, so **Export JSON** writes a file that opens in MVSep's editor and in Stemline again.

- **Canvas:** dark dotted grid. Mouse wheel zooms. Drag empty canvas to pan. Click and drag a node title to move it. Shift+drag on empty canvas draws a selection box; Ctrl+click adds or removes a node. The selected nodes move together.
- **Add nodes:** use the toolbar buttons, right-click empty canvas, or double-click empty canvas. The new node appears at the pointer.
- **Connect:** drag from a port circle to the opposite port. Outputs are on the right (Vocals yellow, Instrumental/Instrum green, Other orange, and so on), inputs are on the left. Click an edge to select it; press Delete or double-click it to remove it. Delete also removes selected nodes (the Input node is kept).
- **Undo/redo/copy/paste:** Ctrl+Z, Ctrl+Y, Ctrl+C, Ctrl+V. Closing with unsaved changes asks **Save / Don't save / Cancel**.
- **Input node:** shows `Uploaded file` and one output. Every graph has one Input node.
- **Algorithm node:** model dropdown (live MVSep catalogue, up to 141 models) and one dropdown per model option (`Vocal model type`, `Overlap`, etc.). Output ports follow the model's outputs.
- **Ensemble node:** **Inputs** count with −/+ (minimum 2), one weight (%) field per input, the total, a red warning when weights are invalid, **Mode** (`Average (waveform)` = `avg_wave`), and one output.
- **Output node:** **Label** (`vocals`, `instrumental`, …) and **Re-encode** (`No re-encode (WAV/16-bit)` = `output_format: 1`, `FLAC (16-bit)` = `2`). Empty or duplicate labels and invalid weights show a red strip on the node. A graph with errors cannot be saved or run.
- **Positions:** node positions are written to `pos`. If an imported node has no `pos`, the editor places it automatically.
- **Linear presets:** **Edit** converts a linear preset to an equivalent graph for display. Saving asks once to confirm the conversion; after that it is stored as a graph preset. MVSep `preset_id` / `?load=` imports keep working unchanged.

![Graph editor](artifacts/ui-graph-editor.png)

### MVSep preset compatibility

- **MVSep web preset graph JSON (import and export):** supported as described above. Imported algorithm options keep their MVSep keys (`model_type` etc.) and are mapped to the API field (`add_optN`) when a job runs. Graph presets run locally in Stemline: each algorithm node creates a MVSep job on your account and uses your credits.
- **MVSep `preset_id`:** import a link such as `https://mvsep.com/presets?load=1628` or JSON such as `{"preset_id": 1628}` / `{"preset_id": 2221, "name": "My MVSep preset"}`. The preset is saved with `mvsepPresetId`; when run, Stemline sends `preset_id` with the audio file to `/api/separation/create` (no `sep_type`, `add_opt*` or `output_format`, as the API documents) and saves one file per returned stem into the song folder. MVSep presets are private to the MVSep account that owns them and run on that account's credits. This behavior is unchanged.
- Known limits: MVSep graph `ensemble` modes other than `avg_wave` are rejected with a clear message; a graph preset with an unsupported node type or a missing port is rejected on import.

## Output layout

Every song gets its own folder under the output root:

```
<output root>\
  Fist Bump\
    Vocal.wav                 ← final vocal (last step)
    Instrumental.wav          ← final instrumental (first step)
    temps\
      01 - Demucs4 HT.wav
      01 - Demucs4 HT (instrumental).wav
      02 - DeEffect vocals by gilliaan.wav
      03 - DeNoise by aufr33 and gabox.wav
  Fist Bump (2)\              ← a second song with the same name; nothing is overwritten
    ...
```

- Intermediate step outputs are named `NN - <model>.<ext>` inside `temps\` (`.wav` or `.flac` according to the step's output format).
- In graph presets, intermediate algorithm files stay in `temps\` as `NN - <model>.<ext>` (extra ports add a suffix such as ` (instrumental)` or ` (other)`), and ensemble results are saved as `NN - ensemble - <output label>.wav`.
- Final `Vocal.<ext>` and `Instrumental.<ext>` are saved in the song folder, outside `temps\`. For graph presets, each `output` node writes `<label>.<ext>` instead (for example `vocals.wav`, `instrumental.wav`).
- If a folder with the same song name already exists, `(2)`, `(3)`… is appended; existing folders are never overwritten.
- **Settings → Delete temps folder after a successful run** removes `temps\` after a successful job. It is off by default.
- Legacy flat outputs from older versions (`<output root>\<song name> - Vocal.wav` / `- Instrumental.wav`) are left untouched; new jobs use the per-song folder layout.
- Resuming a job reuses its saved song folder and checkpoint (`%LOCALAPPDATA%\Stemline\work\`).

## Languages

The default UI language is English. Switch between **English** and **Türkçe** in **Settings → Language**. The choice is saved in `%APPDATA%\Stemline\settings.json`. Old settings in `%APPDATA%\MVSepZinciri\settings.json` are migrated on first launch.

## Screenshots

| Main window | Preset manager | Settings |
|---|---|---|
| ![Main](artifacts/ui-main.png) | ![Presets](artifacts/ui-presets.png) | ![Settings](artifacts/ui-settings.png) |
| ![Graph editor](artifacts/ui-graph-editor.png) | ![About](artifacts/ui-about.png) | ![Updates](artifacts/ui-update.png) |

All screenshots are 1920×1080 native PNGs captured by the headless UI test (no upscaling).

## Brand

Stemline is the second app of the VokalEdit brand family, with its own blue → green identity (`#3FA9FF` → `#3EE08F`) on the shared dark palette. The app icon, title bar, header banner, every dialog header and the **About** window show the logo. Brand files live in `logo/`: `stemline-logo.svg`, `stemline-banner.svg`, `se-256.png`, `se-512.png`, `se-1024.png` and `stemline-banner.png`. The Windows exe icon (`src/Stemline.App/Assets/app.ico`) is generated from `se-256.png`.

## Data folders

- Settings: `%APPDATA%\Stemline\settings.json` (API key DPAPI-encrypted)
- Presets and quick slots: `%APPDATA%\Stemline\presets.json`
- Model list cache: `%LOCALAPPDATA%\Stemline\models-cache.json`
- Work checkpoints: `%LOCALAPPDATA%\Stemline\work\`
- Default output root: `Music\Stemline` (the old default `Music\MVSep Zinciri` is migrated to it when settings are loaded; a custom folder is kept. **Settings → Reset to default** sets it back)

## Build and tests

Requires the **.NET 8 SDK**.

```powershell
# Run from source
dotnet run --project src\Stemline.App -c Release

# Tests
dotnet test tests\Stemline.Core.Tests\Stemline.Core.Tests.csproj -c Release
dotnet test tests\Stemline.UiSmokeTests\Stemline.UiSmokeTests.csproj -c Release

# Single-file Windows exe
dotnet publish src\Stemline.App\Stemline.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o dist\win-x64
```

Or run `.\build.ps1` (Linux: `./build.sh`; UI tests need `libfontconfig1`, or use `SKIP_UI_TESTS=1 ./build.sh`).

The GitHub Actions **Build** workflow runs both test projects, publishes the Windows and Linux apps, and builds the Rust installers with the `installer-windows` and `installer-linux` jobs. Artifacts on every push to `main`: `Stemline-win-x64` (zip), `Stemline-win-x64-exe`, `Stemline-setup-windows` (`stemline-setup.exe`), `Stemline-linux-app`, `Stemline-linux-x64` (tar.gz), `Stemline-linux-deb`. The release job runs only for a commit message that contains `[release v1.5.0]`.

Project layout:

- `src/Stemline.Core`: API client, settings, localization, model catalogue, presets/store/import-export, pipeline runner, output layout, checkpoints, updater (GitHub Releases, SHA256, apply helper)
- `installer/`: Rust/egui setup wizard (`stemline-setup`), Windows payload footer script (`SLSETUP1`), Linux `install.sh` and tar.gz/.deb packaging
- `src/Stemline.App`: Avalonia 11 desktop UI
- `tests/Stemline.Core.Tests`: core/API/preset/output-layout tests
- `tests/Stemline.UiSmokeTests`: headless UI and screenshot tests
- `artifacts/`: 1920×1080 UI screenshots
- `logo/`: Stemline logo and banner (SVG + PNG)

## Notes and limits

- Network calls with a real MVSep key and the real Windows UI were not run in the build sandbox (Linux). The API request formats, model list, presets and output layout are covered by automated tests with a fake API and real 141-model list parsing; do one test song on Windows before batch work.
- Each step uses one MVSep job and credits. Check your credit balance before a long preset.
- In a linear preset run, the final vocal is the last step's main output. The instrumental is the first step's instrumental output when the first model returns one; for presets that do not produce an instrumental, only the main output is saved.
- Graph presets run each algorithm node as a separate MVSep job (parallel branches are still separate jobs, run one after another by Stemline) and each ensemble node locally on your computer.
- MVSep models with special input needs (matchering target/reference, no-upload models) appear in the catalogue, but Stemline sends one audio file as input and does not provide a second reference file or a text prompt for no-upload models.

## Contributing and licence

Bug reports, fixes, translations and feature ideas are welcome through issues and pull requests. Keep changes focused and try the build before you open a pull request. Keep English and Turkish text in sync.

Stemline is released under the MIT licence; see [LICENSE](LICENSE) for details.

© 2027-2028 QuityRolled
