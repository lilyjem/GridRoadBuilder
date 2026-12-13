# 游戏程序集目录 / Game Assemblies Directory

请将《城市：天际线 1》（Cities: Skylines）游戏目录中的托管 DLL 拷贝到此目录（`libs/`）：

## 必需文件 (Required)
- `Assembly-CSharp.dll`
- `ColossalManaged.dll`
- `ICities.dll`
- `UnityEngine.dll`

## 可选文件 (Optional)
- `UnityEngine.UI.dll`（若存在则自动引用）

---

## 来源路径 / Where to find them

- **Windows (Steam)**:
  `C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines\Cities_Data\Managed\`
- **macOS (Steam)**:
  `~/Library/Application Support/Steam/steamapps/common/Cities_Skylines/Cities.app/Contents/Resources/Data/Managed/`

> 说明：这些 `.dll` 均为跨平台 .NET 托管程序集，直接从 Windows 游戏目录拷贝到本机 `libs/` 即可在 macOS 下编译，产物可在 Windows 与 macOS 游戏中使用。

---

## 构建与部署 / Build & Deploy

拷贝上述文件到 `libs/` 后，在项目根目录运行：

```bash
./build.sh
```

构建成功后，输出文件会生成在 `dist/GridRoadBuilder/`（包含 `GridRoadBuilder.dll` 与 `UnifiedUILib.dll`）。
请将整个 `GridRoadBuilder` 文件夹复制到游戏的 Mods 目录：

- **Windows**:
  `%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\GridRoadBuilder\`
- **macOS**:
  `~/Library/Application Support/Colossal Order/Cities_Skylines/Addons/Mods/GridRoadBuilder/`

> 注意：游戏内还需启用 **Unified UI (UUI)** Mod，或在安装后由 UUI 管理工具按钮与快捷键。
