# Grid Road Builder

![Grid Road Builder Preview](workshop/PreviewImage.png)

为《城市：天际线 1》（**Cities: Skylines**）打造的 CS2 风格交互式网格路网建造工具。  
An interactive Cities: Skylines 2-style grid road builder mod for **Cities: Skylines (CS1)**.

[中文说明](#中文说明) | [English](#english)

---

## 中文说明

**当前版本**：`v0.9.0`

**Grid Road Builder** 让你在《城市：天际线 1》中通过 3 次点击绘制任意角度的网格路网，并支持多边形裁剪、道路围合填充、三级路网、多样街区布局、已有道路曲线拆分接入、地形与桥梁适配、地下水管、智能分区预览以及多步安全撤销/重做。

### 核心功能

- **三点式旋转网格与连续扩建**：依次点击起点 A → 方向与长度 B → 宽度 C 一键生成；支持自由拉伸、整街区吸附、等距均分三种模式，可锁定行列数或尺寸、交换横纵轴，并沿已有网格边界连续扩建。
- **多边形裁剪与围合自动填充**：支持绘制任意多边形裁剪内部网格，或直接点击已有道路围合的区域自动填充相连街道与分区。
- **多样街区布局**：内置标准网格、交错 T 型、鱼骨形与低密度尽头路布局。
- **三级路网与单行道**：主干道 / 次干道 / 支路独立配置与出入口间隔设置；支持矩形四边外围道路独立开关、单行道方向预览与交替单行网格；道路选择器支持搜索、跨存档收藏与地图吸管拾取。
- **智能接入与复用已有道路**：按已有道路实际三次贝塞尔曲线拆分，保留切线、单行方向、路名、行道树、分区方向与让行标记；按连续覆盖区间复用已有道路；兼容 81 Tiles 等扩展可建造区域。
- **地形适配与地下水管**：可在模组设置中配置最大坡度、目标坡度与桥梁净空，自动切换地面 / 高架 / 桥梁变体；支持沿路网同步铺设并连接地下水管。
- **智能分区与锁定预览局部编辑**：按路宽动态计算最佳分区间距；支持单一/混合比例分区、预留空地与建造前分区格预览；支持锁定预览后逐段切换道路与临街分区；内置并支持保存/载入自定义预设模板。
- **高性能与安全事务**：空间索引保障大城市流畅预览；大型网格支持容量预检、分批建造、进度显示与中途取消；建造前精确估算造价与预计每周维护费；建造失败自动完整回滚，支持多步安全撤销与重做。

### 快捷键

| 按键 | 功能 |
| --- | --- |
| `Ctrl + Shift + G` | 开关工具（可在 Unified UI 中修改） |
| 鼠标左键 | 放置起点 A / 锁定方向与长度 B / 确认宽度并建造（多边形模式逐点绘制） |
| 鼠标右键 | 退回上一步 / 取消当前批量建造 |
| 按住 `Shift` | 角度吸附（默认 15°，可在模组设置中设为 1°–90°） |
| 按住 `Alt` | 临时关闭节点与网格吸附 |
| 按住 `Ctrl` | 临时吸附整街区尺寸 |
| 按住 `Space` | 查看光标附近碰撞或冲突详情（防止误触） |
| `Enter` | 确认多边形、围合填充或锁定预览的局部编辑 |
| `Ctrl + Z` / `Ctrl + Y` | 撤销 / 重做（macOS 使用 `Cmd + Z` / `Cmd + Y`） |
| `Esc` | 重置当前绘制；空闲时退出工具 |

### 安装与依赖

1. **Steam 创意工坊**：直接订阅并启用本模组即可。
2. **手动安装**：将构建产物目录 `dist/GridRoadBuilder/` 完整复制到游戏 Mods 目录：
   - **Windows**：`%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\GridRoadBuilder\`
   - **macOS**：`~/Library/Application Support/Colossal Order/Cities_Skylines/Addons/Mods/GridRoadBuilder/`

**依赖与说明**：
- **Unified UI (UUI)**：产物内置 `UnifiedUILib.dll`。若已安装 Unified UI，会自动接入统一工具栏并管理快捷键；未安装时也会提供独立按钮。
- **扩展地图**：兼容原版 9/25 格及 81 Tiles 等地图扩展模组。
- **界面语言**：游戏内悬浮面板目前以简体中文为主，部分模组设置项提供中英双语标签。

### 从源码构建与测试

#### 环境要求

- [.NET SDK](https://dotnet.microsoft.com/)（当前测试与基准项目面向 `net11.0`，模组本体面向 `net35` 并自动还原 `Microsoft.NETFramework.ReferenceAssemblies.net35`）
- 《城市：天际线 1》托管程序集（仅编译模组本体时需要，详见 [libs/README.md](libs/README.md)）

#### 运行单元测试（无需游戏 DLL）

测试工程使用纯 C# 模拟宿主验证核心几何、连接、拆分、地形、水管、分区、预算与撤销逻辑：

```bash
dotnet test tests/GridRoadBuilder.Tests/GridRoadBuilder.Tests.csproj -c Release
```

运行空间索引基准测试：

```bash
dotnet run -c Release --project benchmarks/SpatialQueries
```

#### 构建模组

将游戏目录下的以下托管 DLL 拷贝到 `libs/`（完整路径参见 [libs/README.md](libs/README.md)）：
- `Assembly-CSharp.dll`
- `ColossalManaged.dll`
- `ICities.dll`
- `UnityEngine.dll`
- `UnityEngine.UI.dll`（可选）

然后在项目根目录运行：

```bash
./build.sh
```

脚本会先执行全部单元测试，再以 Release 模式编译模组，并将 `GridRoadBuilder.dll` 与 `UnifiedUILib.dll` 输出到 `dist/GridRoadBuilder/`。

### 项目结构

```text
.
├── src/GridRoadBuilder/
│   ├── Core/          # 纯几何、网格规划、布局算法、空间索引与状态机（无 Unity 依赖）
│   ├── Game/          # 游戏路网交互、曲线拆分、地形/桥梁、水管、分区与事务回滚/撤销
│   ├── Tool/          # 交互建造工具与渲染预览
│   ├── UI/            # 游戏内悬浮设置面板与图标生成
│   ├── Mod.cs         # IUserMod 入口与模组选项界面
│   └── ModSettings.cs # 持久化设置与预设存储
├── tests/GridRoadBuilder.Tests/  # 单元测试与模拟宿主测试套件（255 项测试）
├── benchmarks/SpatialQueries/    # 空间索引性能基准程序
├── libs/                         # 本地游戏托管 DLL 目录（不纳入 Git 跟踪）
├── workshop/                     # Steam 创意工坊封面与说明文案
└── build.sh                      # 测试与 Release 打包脚本
```

### 问题反馈

欢迎通过 [GitHub Issues](https://github.com/lilyjem/GridRoadBuilder/issues) 提交 Bug 反馈或功能建议。提交问题时请尽量附上游戏版本、模组列表（如 81 Tiles / UUI 等）及复现步骤。

### 开源协议

本项目基于 [MIT License](LICENSE) 开源。

---

## English

**Current Version**: `v0.9.0`

**Grid Road Builder** brings a Cities: Skylines 2-style interactive grid road builder to **Cities: Skylines (CS1)**. Draw rotated rectangular grids in 3 clicks, clip grids to arbitrary polygons, auto-fill road-enclosed blocks, configure 3-tier road hierarchies and street layouts, auto-connect to existing curved or one-way roads, adapt terrain and water pipes, preview zoning/costs/upkeep, and safely undo or redo every build.

### Key Features

- **3-Point Rotated Grid & Continuous Expansion**: Click Origin (A) → Direction & Length (B) → Width (C) to generate grids; switch between Free, Whole-Block Snap, and Even-Split modes; lock exact dimensions or block counts, swap axes, and expand seamlessly from existing grid edges.
- **Polygon Clipping & Enclosure Auto-Fill**: Draw arbitrary polygons to trim internal grids, or click inside existing road-enclosed blocks to auto-fill connected streets and zones.
- **Street Layouts**: Standard Grid, Staggered T-Junction, Herringbone, and Low-Density Cul-de-sac layouts.
- **3-Tier Hierarchy & One-Way Roads**: Independent Arterial / Collector / Local road selectors with collector intervals and access spacing; independent toggles for all 4 perimeter edges; one-way direction preview and alternating one-way grids; road picker with search, cross-save favorites, and map eyedropper.
- **Smart Auto-Connect & Road Reuse**: Splits existing roads along their actual cubic Bezier curves while preserving tangents, one-way flags, custom names, trees, zoning orientation, and yield signs; reuses overlapping road spans; compatible with 81 Tiles and expanded buildable areas.
- **Terrain Adaptation & Water Pipes**: Configurable maximum slope, target slope, and bridge clearance for automatic ground / elevated / bridge variants; optional underground water pipe layout along the grid.
- **Auto-Zoning, Presets & Local Edit**: Dynamically calculates optimal spacing from road widths; supports single-zone and mixed-ratio zoning with pre-build zone cell preview; lock preview to toggle individual road segments and frontages before committing; save and load custom layout presets.
- **Smooth Performance & Safe Transactions**: Spatial indexing keeps previews smooth in large cities; batched execution with capacity checks, progress, and cancel support; accurate upfront cost and weekly upkeep preview; automatic full rollback on failure plus safe multi-step Undo and Redo.

### Controls & Shortcuts

| Input | Action |
| --- | --- |
| `Ctrl + Shift + G` | Toggle tool (customizable via Unified UI) |
| Left-Click | Place Origin A / lock Direction & Length B / confirm Width & build (or place polygon vertices) |
| Right-Click | Step back / cancel active batch build |
| Hold `Shift` | Angle snapping (15° default, configurable 1°–90° in Mod Options) |
| Hold `Alt` | Temporarily bypass node and grid snapping |
| Hold `Ctrl` | Temporarily snap to whole blocks |
| Hold `Space` | Inspect nearby collision/conflict details |
| `Enter` | Confirm polygon, enclosure fill, or locked preview edits |
| `Ctrl + Z` / `Ctrl + Y` | Undo / Redo (`Cmd + Z` / `Cmd + Y` on macOS) |
| `Esc` | Reset current draft, or exit tool when idle |

### Installation & Dependencies

1. **Steam Workshop**: Subscribe and enable the mod in Content Manager.
2. **Manual Deployment**: Copy the built `dist/GridRoadBuilder/` folder into your Cities: Skylines Mods folder:
   - **Windows**: `%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\GridRoadBuilder\`
   - **macOS**: `~/Library/Application Support/Colossal Order/Cities_Skylines/Addons/Mods/GridRoadBuilder/`

**Notes**:
- **Unified UI (UUI)**: Bundles `UnifiedUILib.dll`. Docks automatically into Unified UI if installed, or provides a standalone button otherwise.
- **Expanded Maps**: Compatible with vanilla 9/25 tiles and 81 Tiles mods.
- **UI Language**: The in-game floating panel is currently primarily in Simplified Chinese (key Mod Options include bilingual labels).

### Building & Testing from Source

#### Prerequisites

- [.NET SDK](https://dotnet.microsoft.com/) (tests and benchmarks target `net11.0`; the mod targets `net35` using `Microsoft.NETFramework.ReferenceAssemblies.net35`)
- Cities: Skylines managed assemblies (required only for building the mod DLL; see [libs/README.md](libs/README.md))

#### Run Unit Tests (No Game DLLs Required)

```bash
dotnet test tests/GridRoadBuilder.Tests/GridRoadBuilder.Tests.csproj -c Release
```

Run the spatial index benchmark:

```bash
dotnet run -c Release --project benchmarks/SpatialQueries
```

#### Build the Mod

Copy the following game assemblies into `libs/` (see [libs/README.md](libs/README.md) for Steam paths):
- `Assembly-CSharp.dll`
- `ColossalManaged.dll`
- `ICities.dll`
- `UnityEngine.dll`
- `UnityEngine.UI.dll` (optional)

Then run from the repository root:

```bash
./build.sh
```

The script runs the full unit test suite, builds the Release mod assembly, and copies `GridRoadBuilder.dll` and `UnifiedUILib.dll` to `dist/GridRoadBuilder/`.

### Project Structure

```text
.
├── src/GridRoadBuilder/
│   ├── Core/          # Pure geometry, grid planning, layout algorithms, spatial index & state machine
│   ├── Game/          # Game integration, Bezier splitting, terrain/bridges, pipes, zoning & undo/redo
│   ├── Tool/          # Interactive road tool and preview rendering
│   ├── UI/            # Floating settings panel and icon generation
│   ├── Mod.cs         # IUserMod entry point and Mod Options UI
│   └── ModSettings.cs # Persistent settings and layout presets
├── tests/GridRoadBuilder.Tests/  # Unit and simulated-host test suite (255 tests)
├── benchmarks/SpatialQueries/    # Spatial query performance benchmark
├── libs/                         # Local game managed DLLs (git-ignored)
├── workshop/                     # Steam Workshop preview image and BBCode description
└── build.sh                      # Test & Release packaging script
```

### Feedback & Issues

Bug reports and feature requests are welcome via [GitHub Issues](https://github.com/lilyjem/GridRoadBuilder/issues). Please include your game version, relevant mods (e.g., 81 Tiles, Unified UI), and reproduction steps when reporting an issue.

### License

This project is licensed under the [MIT License](LICENSE).
