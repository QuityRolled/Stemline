# Stemline

A standalone Windows 10/11 desktop app that builds custom vocal-separation chains from the MVSep API. Pick any model from MVSep's live catalogue, add your own add_opt options, save chains as presets, run them from quick slots, and share presets as JSON files.

![Main window](artifacts/ui-main.png)

## Download

1. Open the [Releases](https://github.com/QuityRolled/Stemline/releases/latest) page.
2. Download `Stemline.exe` (v1.2.0, single file, no .NET install needed).
3. Double-click the exe.

> The exe is unsigned, so Windows SmartScreen may show a warning. Choose **More info → Run anyway**.

## Quick start

1. Get an API key from <https://mvsep.com/en/user-api>.
2. Set it as the `MVSEP_API_KEY` environment variable (recommended) or paste it in **Settings → MVSep API key**. Use **Test connection** to verify it.
3. Add songs with **Add songs** or drag files onto the window.
4. Choose a preset (the default **Standard vocal chain** is Demucs4 HT → DeEffect → Clean Vocals) or create your own in **Presets**.
5. Press **Start separation**. If a job stops, **Resume** skips finished steps and continues the unfinished MVSep job.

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
- **Import/export JSON:** **Export JSON** writes a `stemline-preset` file (format version 1):

  ```json
  {
    "format": "stemline-preset",
    "formatVersion": 1,
    "name": "My chain",
    "steps": [
      { "modelId": 20, "modelName": "Demucs4 HT", "options": { "add_opt1": "0" }, "outputFormat": 1 },
      { "modelId": 138, "modelName": "DeEffect vocals by gilliaan", "options": {}, "outputFormat": 1 }
    ]
  }
  ```

  Sharing a preset = giving this JSON file to someone else. Import also accepts `sep_type` / `model_id`, `output_format`, top-level `add_opt1…` fields and nested `options`. Broken or incomplete files show a clear error (invalid JSON, missing steps, invalid step/model id, unsupported format).

### MVSep preset compatibility (what is supported and what is not)

Verified against MVSep's public full API documentation (`https://www.mvsep.com/en/full_api`) and live algorithm list on 2027-01-01:

- **Supported:** MVSep's preset run API parameter `preset_id`. Import a link such as `https://mvsep.com/presets?load=1628`, or JSON such as `{"preset_id": 1628}`, or `{"preset_id": 2221, "name": "My MVSep preset"}`. The preset is saved with `mvsepPresetId`; when run, Stemline sends `preset_id` with the audio file to `/api/separation/create` (no `sep_type`, `add_opt*` or `output_format`, as the API documents) and saves one file per output node into the song folder. MVSep presets are private to the MVSep account that owns them and run on that account's credits.
- **Not supported:** importing MVSep's own web preset editor export files. The MVSep preset editor at `https://mvsep.com/presets` is available only to signed-in MVSep users; no public API or documentation describes its export/import JSON schema, and no public sample could be verified. Stemline does not guess or silently invent that format: an unknown preset file is rejected with an "unsupported preset format" / "no steps" error. `preset_id` references are the verified way to use MVSep-side presets.
- The Stemline JSON uses the MVSep API field names (`sep_type`, `add_opt1…`, `output_format`) and values that are verified in the public API docs, so a chain built here maps directly onto MVSep API parameters.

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
- Final `Vocal.<ext>` and `Instrumental.<ext>` are saved in the song folder, outside `temps\`.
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

All screenshots are 1920×1080 native PNGs captured by the headless UI test (no upscaling).

## Data folders

- Settings: `%APPDATA%\Stemline\settings.json` (API key DPAPI-encrypted)
- Presets and quick slots: `%APPDATA%\Stemline\presets.json`
- Model list cache: `%LOCALAPPDATA%\Stemline\models-cache.json`
- Work checkpoints: `%LOCALAPPDATA%\Stemline\work\`
- Default output root: `Music\Stemline`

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

Project layout:

- `src/Stemline.Core`: API client, settings, localization, model catalogue, presets/store/import-export, pipeline runner, output layout, checkpoints
- `src/Stemline.App`: Avalonia 11 desktop UI
- `tests/Stemline.Core.Tests`: core/API/preset/output-layout tests
- `tests/Stemline.UiSmokeTests`: headless UI and screenshot tests
- `artifacts/`: 1920×1080 UI screenshots

## Notes and limits

- Network calls with a real MVSep key and the real Windows UI were not run in the build sandbox (Linux). The API request formats, model list, presets and output layout are covered by automated tests with a fake API and real 141-model list parsing; do one test song on Windows before batch work.
- Each step uses one MVSep job and credits. Check your credit balance before a long preset.
- In a preset run, the final vocal is the last step's main output. The instrumental is the first step's instrumental output when the first model returns one; for presets that do not produce an instrumental, only the main output is saved.
- MVSep models with special input needs (matchering target/reference, no-upload models) appear in the catalogue, but Stemline sends one audio file as input and does not provide a second reference file or a text prompt for no-upload models.

## License

MIT © 2027-2028 QuityRolled. See [LICENSE](LICENSE). Turkish README: [README.tr.md](README.tr.md).
