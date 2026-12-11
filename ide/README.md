# CSkript IDE Support (VS Code, Visual Studio, IntelliJ / Rider)

Double-click **`install.bat`** (Windows) to install everything automatically.

## What's included

### 1. Visual Studio Code (`cskript-vscode.vsix`)
- Full syntax highlighting for `.cskript` and `.cskript.disabled`
- Context-aware IntelliSense autocomplete:
  - All **272 CS2 game events + 33 listeners + aliases** when typing `on `
  - All **player, weapon VData, entity, trace, and vector properties** when typing `'s `
  - All **state checks** (`is valid`, `is alive`, `is on ground`, etc.) and **buttons** (`is holding attack2`, etc.)
  - All **chat color tags** (`%red%`, `%green%`, `%gold%`, etc.)
  - Live scanning of your file's `{@options}`, `{variables}`, `function`, and `menu` definitions
- Hover docs + snippets (`cmd`, `on`, `every`, `after`, `loop`, `looprad`, `func`, `menu`, `options`, `cd`, `particle`, `sound`, `beam`, `trace`)
- Manual install: `code --install-extension cskript-vscode.vsix` (or **Extensions -> `...` -> Install from VSIX...**)

### 2. Visual Studio (`visualstudio/cskript/`)
- Native TextMate syntax highlighting, comment toggling (`#`), and auto-indent after `:`
- Auto-installed to `%USERPROFILE%\.vs\Extensions\cskript\` (restart Visual Studio after installing)

### 3. IntelliJ IDEA / Rider / JetBrains IDEs (`jetbrains/`)
- **Live Templates** (`CSkript.xml`): auto-installed to `%APPDATA%\JetBrains\<IDE>\templates\CSkript.xml`
- **Syntax Highlighting** (`cskript-textmate/`): in JetBrains, open **Settings -> Editor -> TextMate Bundles -> `+`** and select `%USERPROFILE%\.cskript-textmate`
