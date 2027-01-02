---
trigger: glob
globs: "**/App.xaml, **/MainWindow.xaml, **/Controls/**/*.cs, **/Converters/**/*.cs, **/ViewModels/**/*.cs"
description: Material 3 Cobalt + Acrylic palette, MVVM conventions, thread safety, and dynamic versioning rules for Pilgrim Cleaner WPF UI files.
---

# Pilgrim Cleaner — WPF Material 3 Cobalt UI Rules

- **Palette (do not revert to legacy `#00E5FF` / `#00FF9D`):** Reuse resources from `App.xaml`:
  - Deep Blue `#0B57D0`, Cobalt `#2575FC`, Teal `#4C8DF6`, Cyan/Ice `#A8C7FA` / `#D3E3FD`, Material Mint `#81C995`, Acrylic Dark `#B80B0F17`, Frosted Surface `#A6121926`, Border `#30A8C7FA`.
- **Typography & shapes:** `Segoe UI Variable Display` / `Segoe UI Variable Text`, card `CornerRadius="12"`, button `CornerRadius="10"` with centered press scaling (`RenderTransformOrigin="0.5,0.5"`).
- **MVVM & threading:** Use `CommunityToolkit.Mvvm` (`[ObservableProperty]`, `[RelayCommand]`) and `BindingOperations.EnableCollectionSynchronization` for background-updated collections. Do not run blocking file/process I/O on the UI thread.
- **Dynamic version:** Never hardcode a version number in XAML or ViewModels — read `AppInfo.Version` / `AppInfo.ShortVersion`.
- **Destructive UX honesty:** Keep `Audit → Review → Clean` transparent, show guarded/skipped counts, and warn before any permanent delete. Never add scareware scores or fake RAM buttons.
- **Maintainability:** Keep `MainWindow.xaml` (~258 KB) clean; prefer extracting cohesive UserControls/Views instead of adding large new inline blocks when refactoring.
