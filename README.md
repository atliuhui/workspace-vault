# Workspace Vault

> Your workspace, safely vaulted: code, files, software, clipboard.

Workspace Vault broadens the scope from *code-only backup* to a general **workspace vault** covering:

- **Code & files** — periodic snapshots of local directories to a NAS or any target, driven by discovery of `.filekeep`, `.gitignore`, or code-project markers inside each source.
- **Installed software** — inventory scanners for git repos, Resilio Sync folders, and package managers (pip, npm, msstore, winget, scoop, macstore, cask, brew), producing CSVs you can back up alongside your files.
- **Clipboard** — a persistent, file-first clipboard history that outlives OS reboots and app restarts.

---

## Products

Workspace Vault ships as two executables built from a shared core:

| Executable | Kind | Runtime | Platforms | Purpose |
|---|---|---|---|---|
| **`wv`** | CLI | .NET 10 + NativeAOT single file | Windows / macOS / Linux | Backup automation — `snapshot` / `preview` |
| **`WorkspaceVault`** | GUI | .NET 10 + Avalonia 12 | Windows / macOS / Linux | Three tabs — **Vaults** (`.filekeep`-driven file selection for docs & code repos), **Clipboard** (persistent clipboard history), **Scanners** (GitRepo, ResilioSync, Pip, Npm, MSStore, Winget, Scoop, MacStore, Cask, Homebrew) |

---

## Concepts

### Sources, units, and modes

A **source** is a single physical root directory listed in `wv-config.yml`. Workspace Vault is *not* a whole-disk tool — you point it at the directories you care about.

Inside each source, `wv` walks the tree looking for **units**. A unit is any directory that carries one of the following markers (checked in this order):

1. **`.filekeep`** — file-selection list (see below). Wins over anything else.
2. **`.gitignore`** — the file set is what `git ls-files` would report (tracked + not-ignored).
3. **Code-project marker** — e.g. `*.csproj`, `*.sln`, `package.json`, `godot.project`, `pyproject.toml`. Workspace Vault applies its bundled `.gitignore` template for the matching language.

When a marker is found, the directory becomes a unit and its subtree is **not** scanned for further markers — the marker governs the whole subtree. If none of the three is found, `wv` keeps descending. Directories where no marker is ever found (Resilio Sync folders, cloud-sync folders that manage themselves, etc.) are simply skipped.

Each source also declares a **packaging mode** that applies to every unit found inside it:

| Mode | Output per unit |
|---|---|
| **`copy`** *(default)* | The unit's selected files are copied preserving their relative paths under the source. |
| **`zip`** | The unit is packed into a single small `.zip` named after the unit's relative path. **One zip per unit** — not one giant zip per source. |

There is no `link` mode; use the GUI's **GitRepo scanner** ([Feature 3.1](#31-gitrepo-scanner)) to inventory clonable remotes instead of storing full copies.

### `.filekeep` — the keep-list marker

`.filekeep` is similar in spirit to `.gitignore` but uses the glob syntax of [`Microsoft.Extensions.FileSystemGlobbing`](https://learn.microsoft.com/dotnet/core/extensions/file-globbing) with `preserveFilterOrder: true`, and reverses the default: **everything is excluded unless a `+` rule includes it.**

- All paths in `.filekeep` are relative to the directory that contains the `.filekeep` (i.e. the unit root).
- Rules are evaluated in **declaration order**; a later `-` can trim what an earlier `+` picked up, and a later `+` can re-add what an earlier `-` removed.
- Each rule begins with a prefix:
  - `+` — **include** matching paths
  - `-` — **exclude** matching paths
- Any line without a `+` / `-` prefix (blank lines, `#` comments, prose) is **ignored**.
- A `.filekeep` with no `+` rules effectively selects nothing; `wv snapshot` emits a **warning** for such units.

Example:

```
# Comments and blank lines are ignored (no + or - prefix).

# 1. Keep all Markdown docs and the logo.
+ docs/**/*.md
+ assets/logo.png

# 2. Drop the throwaway tmp folder that snuck into the include set.
- assets/tmp/**

# 3. But re-add one file inside it that we do want to keep.
#    Because preserveFilterOrder: true, this later `+` wins over the earlier `-`.
+ assets/tmp/keepme.png

# 4. And a later `-` can trim something matched by an earlier `+`.
- docs/drafts/**
```

### `wv-config.yml` — the config file

`wv-config.yml` lives at the user's home directory (`%USERPROFILE%\wv-config.yml` on Windows, `~/wv-config.yml` on macOS/Linux). It is shared between the CLI and the GUI, with each tool reading only the sections it needs:

- The **CLI** reads `sources` and `targets`.
- The **GUI** reads `clipboard` and `scans` (see [Feature 3 — Scanners](#feature-3--scanners)).

A single file can therefore configure the whole product.

```yaml
schema: wv-v1

# Backup destinations. Each target is a NAS share, local folder, or a cloud-synced folder
# (OneDrive, Dropbox, iCloud Drive, etc. — anything that presents as a filesystem path).
targets:
  - name: NAS
    path: \\NAS\WVBackup
  - name: OneDrive
    path: D:\OneDrive\WV

# Sources to back up. Each source's `name` is used as its folder name inside every target.
sources:
  - name: Code
    path: D:\Code
    mode: zip           # one small zip per discovered unit
  - name: Docs
    path: D:\Docs
    # mode: copy        # default; omitted

# GUI: clipboard history (see Feature 2). All keys are optional; defaults shown.
clipboard:
  AutoSave: '${USERPROFILE}/Documents/Clips/AutoSave'
  Favorites: '${USERPROFILE}/Documents/Clips/Favorites'
  MaxAutoSave: 100

# GUI: scanners (see Feature 3). `scans` groups every scanner by kind; each kind
# is an array of entries and each entry writes one CSV. Filesystem scanners take a
# `path`; package-manager scanners take an optional `command` to override the default
# executable.
scans:
  git_repo:
    - name: MyCode
      path: D:\Code
      # output: '${USERPROFILE}/Documents/GitRepos'   # default folder; file is <name>.csv

  resilio_sync:
    - name: MySyncs
      path: C:\Users\Me\syncs

  pip:
    - name: SystemPython
      # command: C:\Python312\python.exe    # optional; default: `python` on PATH

  # npm, msstore, winget, scoop, macstore, cask, brew follow the same shape.
```

Rules:

- `sources[].path` must be an **exact directory** — no glob patterns.
- `sources[].mode` is optional; the default is `copy`.
- Each `sources` entry is mirrored to every `targets` entry as `<target.path>/<source.name>/…`.
- **Choosing a target**:
  - With `--config`: when `targets:` lists more than one entry, use `--target <name>` (a value from `targets[].name`) to pick which one to write to. If omitted and only one target is defined, that target is used; if omitted with multiple targets defined, the run fans out to all of them.
  - With `--source`: pass `--target <path>` — an explicit filesystem path (equivalent to a `targets[].path`), not a name.

---

## CLI (`wv`)

Two subcommands, both take the same option surface.

```
wv snapshot --source <dir> [--mode copy|zip] [--target <path>]
wv snapshot --config <file>                  [--target <name>]
wv preview  --source <dir> [--mode copy|zip] [--target <path>]
wv preview  --config <file>                  [--target <name>]
```

- `snapshot` — perform the backup (write copies / zips **and** the `.snapshot_{yyyyMMdd}.yml` manifest).
- `preview` — write only the `.snapshot_{yyyyMMdd}.yml` manifest to each target; no copies or zips are produced.

Options:

| Option | Description |
|---|---|
| `--source`, `-s` | A single source directory to back up. **Mutually exclusive with `--config`.** |
| `--config`, `-c` | Path to a `wv-config.yml`. **Mutually exclusive with `--source`.** |
| `--mode`, `-m` | `copy` (default) or `zip`. Only valid with `--source`; ignored with `--config` (mode comes from each source entry). |
| `--target`, `-t` | With `--config`: the **name** of one target from `targets:` (omit to fan out to all). With `--source`: a **filesystem path** for the output. |

If neither `--source` nor `--config` is provided, `wv` looks for `~/wv-config.yml` (Windows: `%USERPROFILE%\wv-config.yml`). If none is found, it errors out.

### Snapshot output layout

Each source is mirrored under every target using the source's `name` as the folder name; each discovered unit is placed inside that folder at its **relative path within the source**.

**`mode: copy`** — the unit's file tree is written under `<source.name>/<unit-relative-path>/`, and each source folder gets its own manifest at its root:

```
<target.path>/
  Code/                                 # source name
    .snapshot_20260719.yml              # one manifest per source
    src/MathKnight/                     # unit at D:\Code\src\MathKnight (has .gitignore)
      README.md
      MathKnight.csproj
      ...
    tools/awesome-repo/                 # unit at D:\Code\tools\awesome-repo (has .gitignore)
      ...
  Docs/                                 # another source
    .snapshot_20260719.yml
    manuals/                            # unit at D:\Docs\manuals (has .filekeep)
      guide.md
      ...
```

**`mode: zip`** — each unit becomes one small zip named after its relative path (path separators collapsed to `_`), sitting alongside the tree where a copy would go:

```
<target.path>/
  Code/
    .snapshot_20260719.yml
    src_MathKnight.20260719.zip         # one zip per unit
    tools_awesome-repo.20260719.zip
  Docs/
    .snapshot_20260719.yml
    manuals.20260719.zip
```

A unit at the source root uses the source name itself (e.g. `Docs.20260719.zip`).

For a `--source` run, output goes directly under `<--target>/` without the extra `<source.name>/` folder; the manifest lands at `<--target>/.snapshot_{yyyyMMdd}.yml`.

Each manifest lists every unit processed for that source, its marker kind, resolved mode, and (for `.gitignore`-driven units) commit metadata. See the [manifest schema](#manifest-schema) below.

### Examples

```bash
# Ad-hoc: back up a single tree, copy mode, to a filesystem path.
wv snapshot --source D:\Docs --target \\NAS\DocsBackup

# Same, but zip each discovered unit.
wv snapshot --source D:\Code --target \\NAS\CodeBackup --mode zip

# Full run: obey ~/wv-config.yml, fan out to every target.
wv snapshot

# Same, but only to the target named "NAS".
wv snapshot --target NAS

# Write only the manifest to each target — no copies or zips.
wv preview
```

### Manifest schema

Each run produces one `.snapshot_{yyyyMMdd}.yml` per source, at the **root of that source's folder inside every target** (e.g. `\\NAS\WVBackup\Code\.snapshot_20260719.yml`). A run over N sources therefore writes N manifests per target — each self-contained and describing only its own source.

```yaml
schema: snapshot-v1
created: 2026-07-19T13:22:05+08:00
target:
  name: NAS
  path: \\NAS\WVBackup
source:
  name: Code
  path: D:\Code
  mode: zip
units:
  - relative_path: src/MathKnight
    marker: git                       # file | git | code-template
    template: csharp                  # only present when marker = code-template
    output: src_MathKnight.20260719.zip
    files: 421
    git:
      remote: https://github.com/foo/MathKnight.git
      branch: main
      commit: 4ac91fd...
  - relative_path: tools/awesome-repo
    marker: git
    output: tools_awesome-repo.20260719.zip
    files: 3120
    git:
      remote: https://github.com/other/awesome-repo.git
      branch: main
      commit: c0ffee1...
```

`output` paths are **relative to the manifest's own directory** (i.e. relative to `<target>/<source.name>/`), so a manifest can be read without knowing which target it was written to.

---

## GUI (`WorkspaceVault`)

Cross-platform Avalonia 12 app. The GUI does **not** perform backups — that is the CLI's job. It focuses on interactive tools that benefit from a UI.

The window has three tabs, laid out in logical order — **Vaults → Clipboard → Scanners** — because both Clipboard captures and Scanner CSVs are ultimately just files that can be backed up as Vaults. On launch, the app selects **Clipboard** as the default tab, since it is the most frequently used tab.

### Feature 1 — Vaults (`.filekeep` selection tree)

Manage which files each documents-or-code directory contributes to a backup. In this app, a **vault** is a directory whose contents you have curated with a `.filekeep`; doing so also promotes it into a **unit** (see [Concepts](#sources-units-and-modes)) that `wv snapshot` will process.

**Layout.** The Vaults tab has two panes:

- **Left — Sources.** Every entry from `sources:` in `wv-config.yml` appears as a top-level node, plus any ad-hoc folders you add via `+ Source`. Each source expands to show the units already discovered inside it (any subdirectory that carries a `.filekeep`). Use `+ Unit` to create a new `.filekeep` under the selected source and promote that directory to a unit.
- **Right — Unit editor.** When you select a unit, its directory renders as a tree with a checkbox next to every file and folder. All items start **unchecked** (nothing will be backed up). Ticking a file or folder adds a `+` rule to that unit's `.filekeep`; unticking a descendant of a ticked folder emits a `-` rule to trim the include set. **Save `.filekeep`** writes the rules to disk.

**One `.filekeep` per unit.** A source can hold many units; each `.filekeep` lives at the root of its own unit (e.g. `D:\Docs\manuals\.filekeep`), not at the source root. A source root itself becomes a unit only if you author a `.filekeep` there directly. The tree and the file stay in sync in both directions — edits in the tree rewrite the unit's `.filekeep`, and opening an existing unit renders the tree with the corresponding checkboxes already set.

### Feature 2 — Clipboard history

The GUI polls the OS clipboard once per second. When the content changes, the new item is written to disk as a real file and appears in the history list.

**Storage location**

Clipboard payloads are written to two sibling folders under `Documents/Clips/` by default:

```
Windows: %USERPROFILE%\Documents\Clips\
macOS:   ~/Documents/Clips/
Linux:   ~/Documents/Clips/
   AutoSave/      ← rolling history (newest N items; older ones are pruned)
   Favorites/     ← pinned items (survive the rolling cutoff)
```

All three keys are optional and configurable under `clipboard:` in `wv-config.yml` (see the [config example](#wv-configyml--the-config-file)):

| Key | Default | Description |
|---|---|---|
| `AutoSave` | `${USERPROFILE}/Documents/Clips/AutoSave` (Windows) &nbsp;/&nbsp; `${HOME}/Documents/Clips/AutoSave` (macOS/Linux) | Rolling history folder. |
| `Favorites` | `${USERPROFILE}/Documents/Clips/Favorites` (Windows) &nbsp;/&nbsp; `${HOME}/Documents/Clips/Favorites` (macOS/Linux) | Pinned-items folder. |
| `MaxAutoSave` | `100` | Cap on `AutoSave/`; oldest items pruned beyond this. |

- **Pin / Unpin semantics**: pinning a card **moves** its file from `AutoSave/` to `Favorites/`; unpinning **moves** it back. There is only ever one copy of each payload on disk.
- `AutoSave/` is a rolling store: once `MaxAutoSave` is exceeded, files are pruned by **filename order** (oldest timestamp first).
- `Favorites/` is never auto-pruned. To back it up, add it as a `sources:` entry in `wv-config.yml` with its own `.filekeep` (e.g. `+ **/*`).

**File naming**

Every saved item uses an ISO-8601 timestamp (millisecond precision, colons replaced with `-`) plus a type-specific extension:

```
2026-07-19T13-32-36-171.txt
2026-07-19T13-45-02-004.png
2026-07-19T14-01-19-880.csv
```

**Type → format mapping**

| OS clipboard content | File extension | Payload |
|---|---|---|
| Plain text | `.txt` | UTF-8, no BOM |
| HTML fragment | `.html` | UTF-8 |
| Image (bitmap / PNG) | `.png` | PNG-encoded |
| File list (e.g. from Explorer) | `.csv` | One absolute path per row, no header. **Paths only — files are not duplicated.** |
| Anything else | — | Skipped |

**Change detection**

The watcher hashes `(content-type, payload)` with SHA-256 and compares against the last saved hash. Identical payloads are not written twice in a row, but a later re-copy of the same content **is** written (each occurrence is a fresh timeline entry).

**History UI**

The main window shows a **scrolling, card-based history list**:

- Newest item on top; the list scrolls as new items arrive.
- Each card shows: timestamp, content type, size, and a short preview (text excerpt, image thumbnail, or file-count summary).
- Cards support: copy back to OS clipboard, reveal file in explorer, delete.
- The underlying files remain on disk even after cards are removed from the UI — the disk store is the source of truth.

### Feature 3 — Scanners

Scanners take inventory of assets that are already managed elsewhere — git remotes, Resilio Sync shares, installed packages — and write the result as a **CSV** you can re-consume (re-clone, re-install, or just remember). Full copies of these assets would be wasteful or impossible, so a CSV inventory stands in for them.

All scanners share the same workflow, config shape, and CSV rules. The only differences are the data source and the CSV columns.

#### Common workflow

Every scanner is interactive — the CSV is never written implicitly. Every run goes through the same three steps:

1. **Scan** the configured source and read the existing CSV at `output` (if any). The UI merges both:
   - Entries present in both the scan and the CSV → shown **checked** (they were kept previously).
   - Entries present in the scan but not in the CSV → shown **unchecked** (new; user must opt in).
   - Entries present in the CSV but no longer in the scan → shown as **missing** (informational; they will not be re-saved).
2. **Adjust** checkboxes as needed.
3. **Save** — overwrites the CSV at `output` with the currently-checked entries only. Missing entries are dropped.

The CSV itself is the state: everything in it counts as "checked". No sidecar files.

#### Common config shape

Every scanner in `wv-config.yml` lives under `scans.<kind>` as an **array of entries**. Multiple entries in the same array are allowed (e.g. `scans.pip` for two different Python interpreters, or `scans.scoop` to keep two curated subsets) — as long as their `name`s are unique.

Each entry has:

| Field | Required | Description |
|---|---|---|
| `name` | yes | Logical name; also the default CSV filename (`<name>.csv`). Must be unique within its scanner. |
| `output` | no | CSV output **folder** (the filename `<name>.csv` is always derived from `name`). Defaults to the platform's Documents folder + `<Category>`. Path values may embed `${NAME}` environment-variable tokens (e.g. `${USERPROFILE}` on Windows, `${HOME}` on macOS/Linux); tokens are looked up verbatim and are not translated between operating systems. Overwritten on every save. |
| `path` | filesystem scanners only | Directory to scan. |
| `command` | package-manager scanners only | Override the default executable path (e.g. a specific Python or Node.js). Defaults to the command on `PATH`. |

#### Common CSV format

UTF-8, comma-separated, **with header row**. Column set is per-scanner (see the subsections below).

#### Availability & platform gating

Each scanner registers a GUI tab only when its prerequisites are met on this machine:

- **Platform-restricted** scanners (MSStore, Winget, Scoop: Windows only; MacStore, Cask, Homebrew: macOS only) are hidden on other platforms.
- **External-command** scanners (Pip, Npm, MSStore, Winget, Scoop, MacStore, Cask, Homebrew) are hidden when the underlying executable is not found on `PATH` and no `command` override is configured.
- Filesystem scanners (GitRepo, ResilioSync) are always available.

An entry configured for an unavailable scanner is silently ignored.

#### Summary table

| Scanner | Platforms | Config key | Data source | Default output dir | CSV columns |
|---|---|---|---|---|---|
| GitRepo | all | `scans.git_repo` | walk `path` for `.git/` | `Documents/GitRepos/` | `relative_path,remote_url,branch,commit_sha` |
| ResilioSync | all | `scans.resilio_sync` | walk `path` for `.sync/ID` | `Documents/ResilioSync/` | `relative_path,folder_id,folder_type,owner` |
| Pip (global) | all | `scans.pip` | `<python> -m pip list --format json` | `Documents/PipGlobal/` | `name,version` |
| Npm (global) | all | `scans.npm` | `npm ls -g --depth 0 --json` | `Documents/NpmGlobal/` | `name,version` |
| MSStore | Windows | `scans.msstore` | `winget export -o - --source msstore` | `Documents/MSStore/` | `id,name,version` |
| Winget | Windows | `scans.winget` | `winget export -o - --source winget` | `Documents/Winget/` | `id,name,version` |
| Scoop | Windows | `scans.scoop` | `scoop export` | `Documents/Scoop/` | `name,version,bucket` |
| MacStore | macOS | `scans.macstore` | `mas list` | `Documents/MacStore/` | `id,name,version` |
| Cask | macOS | `scans.cask` | `brew list --cask --versions` | `Documents/Cask/` | `name,version` |
| Homebrew | macOS | `scans.brew` | `brew list --formula --versions` | `Documents/Homebrew/` | `name,version` |

#### 3.1 GitRepo scanner

Recursively scans `path` for git working copies (identified by a `.git/` directory) and produces a CSV of remote URLs. Purpose: remember which repos you had cloned locally without keeping full working copies around.

```yaml
scans:
  git_repo:
    - name: MyCode
      path: D:\Code
```

Columns:

- `relative_path` — repo path relative to the scan root, forward-slash separated.
- `remote_url` — value of `remote.origin.url`; blank if no `origin` remote is set.
- `branch` — currently checked-out branch (blank if detached HEAD).
- `commit_sha` — full commit hash of `HEAD`.

Repos without an `origin` remote are still listed (empty `remote_url`) so nothing is silently dropped.

#### 3.2 ResilioSync scanner

Recursively scans `path` for [Resilio Sync](https://www.resilio.com/) shared folders (identified by a `.sync/ID` file) and produces a CSV of folder metadata. Purpose: inventory of what this machine syncs.

```yaml
scans:
  resilio_sync:
    - name: MySyncs
      path: C:\Users\Me\syncs
```

Columns:

- `relative_path` — folder path relative to the scan root, forward-slash separated.
- `folder_id` — hex-encoded contents of `.sync/ID` (lowercase).
- `folder_type` — integer `type` parsed from the bencoded `.sync/FolderType` blob.
- `owner` — `owner` string parsed from `.sync/FolderType`; blank if missing.

> **Note.** Resilio Sync's share secrets are stored inside Resilio Sync's own configuration, **not** in `.sync/`. The CSV is therefore only a local inventory — it cannot on its own re-join those shares from another machine.

#### 3.3 Pip (global) scanner

Lists packages installed globally in a given Python environment. Purpose: reproducible bootstrap of CLI tools installed with `pip install <tool>`.

```yaml
scans:
  pip:
    - name: SystemPython
      # command: C:\Python312\python.exe        # optional
    - name: Pyenv312
      command: C:\Users\Me\.pyenv\pyenv-win\versions\3.12.5\python.exe
```

Executable resolution: `command` if set, else `python` on `PATH`, else `python3` on `PATH`. Command run: `<command> -m pip list --format json --disable-pip-version-check`.

Columns: `name,version`.

#### 3.4 Npm (global) scanner

Lists packages installed globally in Node.js. Purpose: reproducible bootstrap of CLI tools installed with `npm install -g <tool>`.

```yaml
scans:
  npm:
    - name: SystemNpm
```

Executable resolution: `command` if set, else `npm` on `PATH`. Command run: `<command> ls -g --depth 0 --json`.

Columns: `name,version`.

#### 3.5 MSStore scanner *(Windows)*

Lists apps installed from the **Microsoft Store** source of Windows Package Manager. Kept separate from `scans.winget` because the two sources use different id namespaces and are re-installed with different flags.

```yaml
scans:
  msstore:
    - name: MyMsStore
```

Executable resolution: `command` if set, else `winget` on `PATH` (same binary as the Winget scanner). Command run: `<command> export -o - --source msstore --accept-source-agreements` (JSON output).

Columns: `id,name,version`.

#### 3.6 Winget scanner *(Windows)*

Lists apps installed from the default [Windows Package Manager](https://learn.microsoft.com/windows/package-manager/) source (`winget`). Microsoft Store apps are handled separately by the [MSStore scanner](#35-msstore-scanner-windows).

```yaml
scans:
  winget:
    - name: MyWinget
```

Executable resolution: `command` if set, else `winget` on `PATH`. Command run: `<command> export -o - --source winget --accept-source-agreements` (JSON output).

Columns: `id,name,version`.

#### 3.7 Scoop scanner *(Windows)*

Lists apps installed via [Scoop](https://scoop.sh/).

```yaml
scans:
  scoop:
    - name: MyScoop
      command:   # optional
      output:    # optional
```

Executable resolution: `command` if set, else `scoop` on `PATH`. Command run: `<command> export` (JSON output; only the `apps` array is used).

Columns: `name,version,bucket`.

#### 3.8 MacStore scanner *(macOS)*

Lists apps installed via the [`mas`](https://github.com/mas-cli/mas) CLI (Mac App Store).

```yaml
scans:
  macstore:
    - name: MyMacStore
```

Executable resolution: `command` if set, else `mas` on `PATH`. Command run: `<command> list`.

Columns: `id,name,version`.

#### 3.9 Cask scanner *(macOS)*

Lists Homebrew **casks** (GUI apps distributed as `.app` bundles) installed via `brew install --cask …`. Kept separate from formulae because the two ecosystems reinstall independently and their names may collide.

```yaml
scans:
  cask:
    - name: MyCasks
```

Executable resolution: `command` if set, else `brew` on `PATH` (same binary as the Homebrew scanner). Command run: `<command> list --cask --versions`.

Columns: `name,version`.

#### 3.10 Homebrew scanner *(macOS)*

Lists Homebrew **formulae** installed via [Homebrew](https://brew.sh/) (CLI tools and libraries). Casks are handled separately by the [Cask scanner](#39-cask-scanner-macos).

```yaml
scans:
  brew:
    - name: MyBrew
```

Executable resolution: `command` if set, else `brew` on `PATH`. Command run: `<command> list --formula --versions`.

Columns: `name,version`.

---

## Development

Source layout, prerequisites, and build/publish commands live in [DEVELOPMENT.md](DEVELOPMENT.md).

---

## License

MIT
