# Development

Everything a contributor needs to build, publish, and understand the source layout for Workspace Vault.

## Repository layout

```
workspace-vault/
  WorkspaceVault.slnx
  src/
    WorkspaceVault.Core/            # shared library (discovery, matcher, config, manifest, git)
    WorkspaceVault.Cli/             # → wv (NativeAOT single file)
    WorkspaceVault.App/             # → WorkspaceVault (Avalonia GUI)
  tools/
    build.ps1
    debug.ps1
    prepare-aot.ps1
    worktree-to-base.ps1
  README.md
  DEVELOPMENT.md
  LICENSE
```

## Requirements

- **Build**: [.NET 10 SDK](https://dotnet.microsoft.com/download)
- **CLI runtime**: none (single-file NativeAOT); `git` on `PATH` is required at run time when a directory resolves to the `git` strategy.
- **GUI runtime**: none on Windows/macOS; on Linux, the standard Avalonia dependencies (fontconfig, libX11, …).

## Build

Everyday builds go through the helper script:

```powershell
# Publish every executable project under src/ for the current host into dist/<rid>/<project>/
./tools/build.ps1

# Cross-publish for one or more RIDs
./tools/build.ps1 -Runtime win-x64,osx-arm64,linux-x64
```

Behind the scenes it runs, per project × runtime:

```bash
# Build everything
dotnet build WorkspaceVault.slnx

# Publish the CLI (per platform, single-file NativeAOT)
dotnet publish src/WorkspaceVault.Cli/WorkspaceVault.Cli.csproj -c Release -r win-x64
dotnet publish src/WorkspaceVault.Cli/WorkspaceVault.Cli.csproj -c Release -r osx-arm64
dotnet publish src/WorkspaceVault.Cli/WorkspaceVault.Cli.csproj -c Release -r linux-x64

# Publish the GUI (per platform)
dotnet publish src/WorkspaceVault.App/WorkspaceVault.App.csproj -c Release -r win-x64
dotnet publish src/WorkspaceVault.App/WorkspaceVault.App.csproj -c Release -r osx-arm64
dotnet publish src/WorkspaceVault.App/WorkspaceVault.App.csproj -c Release -r linux-x64
```

Output:

- CLI: `dist/<rid>/WorkspaceVault.Cli/wv[.exe]`
- GUI: `dist/<rid>/WorkspaceVault.App/WorkspaceVault[.exe]`

## Icons

The GUI uses [**fluent-system-icons**](https://github.com/microsoft/fluent-system-icons) — Microsoft's open-source icon set — via the [`FluentIcons.Avalonia.Fluent`](https://www.nuget.org/packages/FluentIcons.Avalonia.Fluent) NuGet package. Everything you see in the nav bar, tray menu, and card actions comes from this set; do not mix in ad-hoc SVGs or emoji glyphs.

Basic usage in XAML:

```xml
xmlns:ic="using:FluentIcons.Avalonia.Fluent"
...
<!-- Standalone icon -->
<ic:SymbolIcon Symbol="FolderOpen" IconVariant="Color" FontSize="16" />

<!-- Icon inside FluentAvalonia's navigation view -->
<ui:FANavigationViewItem Content="Vaults" Tag="vaults">
  <ui:FANavigationViewItem.IconSource>
    <ic:SymbolIconSource Symbol="FolderOpen" IconVariant="Color" />
  </ui:FANavigationViewItem.IconSource>
</ui:FANavigationViewItem>
```

Choosing a symbol and variant:

- Browse the full catalog at <https://github.com/microsoft/fluent-system-icons> or the interactive gallery at <https://aka.ms/fluent-icons> — every entry there is available via the same enum name on `Symbol`.
- Use **`IconVariant="Color"`** for nav-level, brand-forward icons (Clipboard, FolderOpen, ArrowSyncCircle, …). Use **`IconVariant="Regular"`** (default) for inline actions inside cards or menus. Use **`Filled`** for selection/emphasis states.
- For window and tray icons, rasterize a `SymbolIcon` through `IconRenderer.RenderSymbol(...)` (see `src/WorkspaceVault.App/IconRenderer.cs`) — that keeps the whole app on one icon set.
