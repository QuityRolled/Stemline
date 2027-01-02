<img src="../logo/se-128.png" width="64" alt="Stemline">

# Stemline — installation and usage guide

Stemline is a Windows 10/11 and Linux desktop app. It uses the MVSep API to separate songs with chains you build from MVSep's live model list. Stemline is the second app of the VokalEdit brand family (blue → green identity); the **About** button in the top bar shows the version and license.

## 1. Install

**Windows (v1.5.0)**

1. Download `stemline-setup.exe` from the [latest release](https://github.com/QuityRolled/Stemline/releases/latest).
2. Run it. The setup wizard has English/Türkçe language choice, a target folder (default `%LOCALAPPDATA%\Stemline`), desktop/Start menu shortcuts and **Launch Stemline after install**. It installs per user, so no admin rights are needed.
3. If Windows SmartScreen warns about an unsigned app, choose **More info → Run anyway**.
4. Portable alternative: `Stemline-win-x64.zip` contains `Stemline.exe`; put it anywhere and run it without installing.

**Linux (v1.5.0)**

1. Download `Stemline-linux-x64.tar.gz` and extract it.
2. Run `./Stemline-linux-x64/install.sh`. It opens the same Rust setup wizard (default `~/.local/share/Stemline`) and can create an application menu entry and desktop launcher. Silent: `./install.sh --silent --dir ~/.local/share/Stemline --no-launch`.
3. Or install `Stemline-linux-amd64.deb` with `sudo apt install ./Stemline-linux-amd64.deb`.

Settings and presets are stored per user under `%APPDATA%\Stemline\` on Windows and `~/.config/Stemline` / `~/.local/share/Stemline` on Linux.

### Updates

Stemline checks GitHub Releases (`QuityRolled/Stemline`) once a day silently when **Settings → Updates → Check for updates automatically** is on. When a new version exists, a window shows the version and release notes with **Update now** and **Later**. Nothing is downloaded without **Update now**; after the download finishes, **Restart** applies the update (SHA256-checked). X and Esc close the window. If a job is running or changes are unsaved, Stemline warns first. **Check now** checks immediately and shows the current version.

## 2. API key

Get a key from your MVSep account: <https://mvsep.com/en/user-api>.

### Option A — environment variable (recommended)

Set a user environment variable named `MVSEP_API_KEY` and restart Stemline:

- Windows Settings → System → About → Advanced system settings → Environment Variables → User variables → **New**.
- Variable name: `MVSEP_API_KEY`
- Variable value: your key.

When the variable is set, the app shows **Key read from Secret**, the key field in Settings is locked, and the key is never written to the settings file, logs or presets. To change the key, change the environment variable and restart the app.

PowerShell (current user, persistent):

```powershell
[Environment]::SetEnvironmentVariable('MVSEP_API_KEY', '<your key>', 'User')
```

Do not put the key value in a file, a script, a command line you share, or the repository. Set it only in your own environment.

### Option B — Settings

1. Open **Settings**.
2. Paste the key into **MVSep API key**.
3. Press **Save** and then **Test connection**.

The key is stored in `%APPDATA%\Stemline\settings.json`, encrypted with Windows DPAPI for the current user.

If an old `MVSepZinciri` installation exists, its `%APPDATA%\MVSepZinciri\settings.json` is moved to `%APPDATA%\Stemline\settings.json` on first launch; the saved key is kept. If that settings file still contains the old default output folder `Music\MVSep Zinciri`, it becomes `Music\Stemline`.

## 3. First run

1. **Server:** the default is **Global** (automatic routing). The connection test checks all MVSep regions.
2. **Timeout:** default 60 seconds per request; retries wait 2, 4 and 8 seconds (4 attempts total).
3. **Output folder:** default `Music\Stemline`; change it with **⋯ → Change output folder…** or in Settings. The Settings screen shows the full path; **Reset to default** sets it back to `Music\Stemline`.
   - Settings from an older version that still point to the old default `Music\MVSep Zinciri` are moved to `Music\Stemline` automatically when settings load. A folder you chose yourself is kept.
4. **Language:** English (default) or Türkçe in Settings.
5. **Clean temps after a successful run:** off by default. Turn it on if you do not want to keep intermediate step files.

## 4. Separate songs

1. Press **Add songs**, or drag audio files onto the window, or use **⋯ → Paste file path**.
   Supported: MP3, WAV, FLAC, OGG, WEBM, M4A, AAC, MP4.
2. Pick a preset in the **PRESET** list, or click one of the **QUICK SLOTS 1–9** (a filled slot selects and starts; an empty slot takes the selected preset).
3. Press **Start separation**. Songs run one after another; progress and the raw log are shown.
4. If a song stops with an error, fix the cause (network, key, credits) and press **Resume**. Finished steps are reused, and an unfinished MVSep job is polled again with its saved hash.

## 5. Output folder layout

```
<output root>\
  <song name>\
    Vocal.<wav|flac>
    Instrumental.<wav|flac>
    temps\
      01 - <model name>.<wav|flac>
      01 - <model name> (instrumental).<wav|flac>
      02 - <model name>.<wav|flac>
      ...
```

- Each step writes its intermediate file in `temps\`, numbered by step order.
- Final `Vocal` (last step output) and `Instrumental` (first step instrumental, when the model returns one) are written in the song folder, outside `temps\`.
- If `<song name>` already exists and is not empty, `(2)`, `(3)`… is used instead — nothing is overwritten.
- Output format follows each step's setting: WAV 16-bit (`output_format=1`) or FLAC 16-bit (`output_format=2`). The extension of the final file is the format of the step that produced it.
- Older flat files (`<output root>\<song name> - Vocal.wav` etc.) are not touched.

## 6. Presets

Open **Presets** in the top bar.

### Model list

- The app loads the full live list from MVSep (`GET /api/app/algorithms?scopes=single_upload,no_upload,matchering_upload`, no token). The status at the top of the "Add step" box shows whether the list is live, from cache, or the built-in short list.
- Use **Group** to filter by category and **Model** to choose a model.
- Model options (add_opt1/2/3+) appear as dropdowns; if a field has no fixed options, a text box is shown.
- **Refresh models** reloads the live list. If the request fails, the app falls back to `%LOCALAPPDATA%\Stemline\models-cache.json`, then to the built-in short list, and says so in the status line.

### Build and save

1. Press **New preset**.
2. Enter a preset name.
3. Pick Group, Model, options and **Output format**, then press **Add step**. Repeat for each step; use ↑ / ↓ / Remove to adjust.
4. Choose a quick slot in **Assign to slot** if you want one-click access.
5. Press **Save as new** (new preset) or **Save changes** (update the selected preset, including renaming it).

Step 1 receives the input song. Each later step receives the main output of the previous step. The first step should normally be a model that produces vocals and instrumental (for example Demucs4 HT or an Ensemble).

### Manage

- **Copy** duplicates the selected preset.
- **Delete** removes it (the last remaining preset cannot be deleted).
- **Move up / Move down** change the order.
- **Export JSON** writes an MVSep preset graph file (`{ "name": "...", "graph": { "version": 1, "nodes": {...}, "edges": [...] } }`). You can share it, import it into MVSep's web preset editor, or import it into Stemline again (round-trip).
- **Import JSON / MVSep link** accepts an MVSep preset graph JSON (exported from the MVSep web preset editor), an older Stemline `stemline-preset` step JSON, an MVSep preset link (`https://mvsep.com/presets?load=ID`) or `{"preset_id": ID}`.
- Presets and slot assignments are stored in `%APPDATA%\Stemline\presets.json`.

### Graph presets

- Node types in an MVSep graph: `input` (source, output port `out`), `algorithm` (`params.render_id` = MVSep `sep_type`, `params.options` object or `[]`; options use MVSep keys such as `model_type` and are mapped to `add_optN` when a job runs), `ensemble` (`inputs`, space-separated `weights`, `mode: avg_wave`; inputs `in1…inN`, output `out`), `output` (`label`; input `in`). `pos` is editor layout only.
- Parallel branches run in dependency order. An `ensemble` node mixes its inputs sample by sample as a weighted average (`avg_wave`) into a 16-bit WAV on your computer. Inputs must be WAV (16/24/32-bit PCM or 32-bit float) with the same sample rate, channels and length; FLAC inputs are not supported for ensemble.
- Every `output` node is saved in the song folder under its `label` (for example `vocals.wav`, `instrumental.wav`); the extension follows the source file.
- Intermediate algorithm files stay in `temps\NN - <model>.<ext>` (extra ports add ` (instrumental)` / ` (other)`); ensemble results are saved as `temps\NN - ensemble - <output label>.wav`.
- Use **Edit** on a graph preset (or on a linear preset) to open the visual graph editor. The editor reads and writes MVSep graph v1 JSON.

### Visual graph editor

- **Add a node:** use **Add algorithm**, **Add ensemble**, **Add output**, or right-click / double-click empty canvas. The node appears at the pointer.
- **Move and select:** drag a node by its title. Drag empty canvas to pan; mouse wheel zooms. Shift+drag on empty canvas draws a selection box; Ctrl+click toggles selection; selected nodes move together.
- **Connect:** drag from an output socket (right, coloured by stem) to an input socket (left). Click an edge to select it; Delete or double-click removes it. Delete also removes selected nodes (Input is kept).
- **A node's red strip** explains an error on that node: a cycle, a missing port, a duplicate connection, the same output connected twice to one node, an empty or duplicate output label, an invalid ensemble weight, or an ensemble with fewer than 2 inputs. A graph with errors cannot be saved or run.
- **Algorithm node:** choose a model from the live catalogue and set each model option with its dropdown. **Ensemble node:** change **Inputs** with −/+ (minimum 2), enter a weight (%) for each input and pick the mode (`Average (waveform)` = `avg_wave`). **Output node:** set the **Label** and **Re-encode** (`No re-encode (WAV/16-bit)` = `output_format: 1`, `FLAC (16-bit)` = `2`).
- **Undo/redo/copy/paste:** Ctrl+Z, Ctrl+Y, Ctrl+C, Ctrl+V. Closing with unsaved changes asks **Save / Don't save / Cancel**.
- **Export JSON** writes the graph in MVSep format, including node `pos` values. Imported nodes without `pos` are placed automatically. A linear preset opens as an equivalent graph; saving it asks once to confirm converting it to a graph preset. MVSep `preset_id` / `?load=` presets stay read-only.

### Import errors

A broken or incomplete file shows a clear message in the dialog: empty file, invalid JSON, unknown node type, unsupported graph version, missing input or output node, missing/invalid port, duplicate connection, cycles, invalid ensemble weights or mode, invalid/duplicate output label, missing steps, invalid step/model id, or an unsupported preset format. Older Stemline step aliases are still accepted: `modelId` / `model_id` / `sep_type`, `modelName` / `model_name` / `name`, `outputFormat` / `output_format`, and `add_opt1…` either under `options` or at the top level of the step.

### MVSep preset compatibility

- **MVSep web preset graph JSON (import and export):** supported. Graph presets run locally in Stemline: each algorithm node creates a MVSep job on your account and uses your credits. Options imported from MVSep (`model_type` etc.) are preserved on export and mapped to `add_optN` when a job runs.
- **Runs on your MVSep account by `preset_id`:** import a link or `{"preset_id": ID}`. The preset has no local graph; when run, Stemline sends `preset_id` with the audio file and saves every returned stem into the song folder. This uses the MVSep account's own saved preset and credits. This behavior is unchanged.
- Known limits: ensemble modes other than `avg_wave` are rejected with a clear message; FLAC cannot be used as an ensemble input.

## 7. Troubleshooting

- **"No MVSep API key"**: set `MVSEP_API_KEY` or enter the key in Settings, then press **Test connection**.
- **401 / invalid key**: check the key in your MVSep account; environment variable changes need an app restart.
- **Unreachable server in the test**: try another server or Global, check the network/proxy.
- **Model list is from cache or built-in**: the live request failed; press **Refresh models** when online. The cached list stays usable.
- **A step failed**: the finished steps are kept; press **Resume**. Use **Log → Copy** to copy the log (it never contains the API key).
- **Reset presets**: close the app and delete or rename `%APPDATA%\Stemline\presets.json`; the default chain is created again. Deleting `%LOCALAPPDATA%\Stemline\models-cache.json` refreshes the model cache.

## 8. Notes

- Every step and every algorithm node in a graph uses one MVSep job and the account's credits.
- Models with special inputs (matchering target/reference, no-upload text models) are listed but Stemline only sends one audio file; matchering and no-upload models may not be usable from Stemline.
- Run one test song after installing to confirm your account, key, server and chosen preset.
