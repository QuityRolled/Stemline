# Stemline — installation and usage guide

Stemline is a portable Windows 10/11 desktop app. It uses the MVSep API to separate songs with chains you build from MVSep's live model list.

## 1. Install

1. Download `Stemline.exe` from the [latest release](https://github.com/QuityRolled/Stemline/releases/latest).
2. Put the single exe anywhere you like (for example `C:\Tools\Stemline\Stemline.exe`). No installer and no .NET runtime are needed.
3. Double-click it. If Windows SmartScreen warns about an unsigned app, choose **More info → Run anyway**.
4. No admin rights are needed. Settings and presets are stored per user under `%APPDATA%\Stemline\`.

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

If an old `MVSepZinciri` installation exists, its `%APPDATA%\MVSepZinciri\settings.json` is moved to `%APPDATA%\Stemline\settings.json` on first launch; the saved key is kept.

## 3. First run

1. **Server:** the default is **Global** (automatic routing). The connection test checks all MVSep regions.
2. **Timeout:** default 60 seconds per request; retries wait 2, 4 and 8 seconds (4 attempts total).
3. **Output folder:** default `Music\Stemline`; change it with **⋯ → Change output folder…** or in Settings.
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
- **Export JSON** writes a `stemline-preset` file that you can share.
- **Import JSON / MVSep link** accepts a Stemline preset JSON, an MVSep preset link (`https://mvsep.com/presets?load=ID`) or `{"preset_id": ID}`.
- Presets and slot assignments are stored in `%APPDATA%\Stemline\presets.json`.

### Import errors

A broken or incomplete file shows a clear message in the dialog: empty file, invalid JSON, missing steps, invalid step/model id, or an unsupported preset format. Accepted aliases for step fields: `modelId` / `model_id` / `sep_type`, `modelName` / `model_name` / `name`, `outputFormat` / `output_format`, and `add_opt1…` either under `options` or at the top level of the step.

### MVSep preset compatibility

- **Runs on your MVSep account by `preset_id`:** import a link or `{"preset_id": ID}`. The preset has no local steps; when run, Stemline sends `preset_id` with the audio file and saves every output node into the song folder. This uses the MVSep account's own saved preset and credits.
- **MVSep web preset export files are not parsed.** MVSep's preset editor (`mvsep.com/presets`) requires a signed-in MVSep account and its export/import file format is not publicly documented. Stemline does not guess the format; such a file is rejected with an unsupported-format or no-steps error.
- `preset_id` is the verified MVSep API feature (MVSep full API docs, `POST /api/separation/create`).

## 7. Troubleshooting

- **"No MVSep API key"**: set `MVSEP_API_KEY` or enter the key in Settings, then press **Test connection**.
- **401 / invalid key**: check the key in your MVSep account; environment variable changes need an app restart.
- **Unreachable server in the test**: try another server or Global, check the network/proxy.
- **Model list is from cache or built-in**: the live request failed; press **Refresh models** when online. The cached list stays usable.
- **A step failed**: the finished steps are kept; press **Resume**. Use **Log → Copy** to copy the log (it never contains the API key).
- **Reset presets**: close the app and delete or rename `%APPDATA%\Stemline\presets.json`; the default chain is created again. Deleting `%LOCALAPPDATA%\Stemline\models-cache.json` refreshes the model cache.

## 8. Notes

- Every step uses one MVSep job and the account's credits.
- Models with special inputs (matchering target/reference, no-upload text models) are listed but Stemline only sends one audio file; matchering and no-upload models may not be usable from Stemline.
- Run one test song after installing to confirm your account, key, server and chosen preset.
