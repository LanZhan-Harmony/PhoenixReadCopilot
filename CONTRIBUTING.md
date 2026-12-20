# 贡献指南 (CONTRIBUTING)

欢迎为 **红果助理 (PhoenixReadCopilot)** 贡献代码！在开始开发前，请确保已配置好以下环境，并遵循仓库根目录 [AGENTS.md](AGENTS.md) 中的架构与编码规范。

---

## 1. 环境准备

- **操作系统**：Windows 10 (19041+) 或 Windows 11（建议在系统设置中开启**开发者模式**，以便调试和侧载 MSIX 包）
- **编译工具链**：Visual Studio（或 Visual Studio Build Tools），需包含：
  - **WinUI 应用程序开发**（.NET 11 SDK）
  - **使用 C++ 的桌面开发**（Native AOT 链接所需的 MSVC 工具链）
- **WinApp CLI**（可选，用于命令行运行应用）：`winapp`

---

## 2. 补全 mpv 依赖库

由于播放器依赖的 `libmpv-2.dll` 体积较大且对应目录已被 `.gitignore` 忽略，克隆仓库后需要手动补全对应架构的动态库：

1. 前往 [Releases · LanZhan-Harmony/mpv-winbuild](https://github.com/LanZhan-Harmony/mpv-winbuild/releases) 下载对应架构的 `mpv-dev-{arch}-*.7z` 压缩包。
2. 从压缩包中解压出 **`libmpv-2.dll`**（无需解压头文件与 `libmpv.dll.a`），放置到以下对应目录：

| 平台架构 | 下载文件 | 解压目标路径 |
| --- | --- | --- |
| **x64**（日常开发推荐） | `mpv-dev-x86_64-*.7z` | `src/Desktop/PhoenixReadCopilot/Assets/Player/x64/libmpv-2.dll` |
| **x86** | `mpv-dev-i686-*.7z` | `src/Desktop/PhoenixReadCopilot/Assets/Player/x86/libmpv-2.dll` |
| **ARM64** | `mpv-dev-aarch64-*.7z` | `src/Desktop/PhoenixReadCopilot/Assets/Player/arm64/libmpv-2.dll` |

> [!NOTE]
> - 日常开发调试只需补全 **`x64`** 架构的 `libmpv-2.dll` 即可；如需构建或发布 `x86` / `ARM64` 版本，请同时补全对应架构的文件。
> - 编译与发布时，各平台发布配置文件（`src/Desktop/PhoenixReadCopilot/Properties/PublishProfiles/win-*.pubxml`）会自动将对应目录中的 `libmpv-2.dll` 复制到输出目录根目录。
> - 如果缺少 `libmpv-2.dll`，项目仍可正常编译，但运行时视频播放功能将无法加载 mpv 引擎。

---

## 3. 编译 (Build)

本项目包含 `x64` / `ARM64` 多平台配置，日常编译与调试时**建议显式指定 `Platform=x64`** 以获得最快的构建速度：

```powershell
# 编译 Debug (x64)
dotnet build src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -p:Platform=x64 -c Debug

# 编译 Release (x64)
dotnet build src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -p:Platform=x64 -c Release
```

---

## 4. 运行与调试 (Run)

### Visual Studio 调试（推荐）

1. 打开 `PhoenixReadCopilot.slnx` 解决方案文件。
2. 将解决方案平台切换为 **`x64`**，启动项目设为 **`PhoenixReadCopilot`**。
3. 等待 NuGet 包还原完成。
4. 按 `F5` 启动调试。

### 命令行运行

```powershell
winapp run -p x64
```

---

## 5. 发布 (Publish)

主工程已默认开启 Native AOT（`<PublishAot>true</PublishAot>`）与 Windows App SDK 自包含（`<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>`），支持 **MSIX 打包** 与 **非打包（绿色免安装）** 两种发布方式。

> [!NOTE]
> 发布前如需修改版本号，请更新 `src/Desktop/PhoenixReadCopilot/Package.appxmanifest` 中的 `<Identity Version="..." />`。

### 5.1 打包发布 (MSIX)

使用命令行生成 `.msix` 安装包（x64）：

```powershell
dotnet build src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -c Release -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true
```

- 也可以在 Visual Studio 中右键 `PhoenixReadCopilot` 项目 -> **打包和发布** -> **创建应用包**。
- **输出位置**：`src/Desktop/PhoenixReadCopilot/AppPackages/`
- 如需打包 `ARM64`，将 `-p:Platform=x64` 替换为 `ARM64`。

### 5.2 不打包发布 (Unpackaged)

使用命令行生成非打包目录版本（x64）：

```powershell
dotnet publish src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -c Release -p:Platform=x64 -p:WindowsPackageType=None -p:DebugType=none
```

- **参数说明**：
  - `-p:WindowsPackageType=None`：关闭 MSIX 打包，切换为非打包运行时资源。
  - `-p:DebugType=none`：不生成本地符号。
- **输出位置**：`src/Desktop/PhoenixReadCopilot/bin/Release/net11.0-windows10.0.26100.0/win-x64/publish/`
- 如需发布 `ARM64`，将 `-p:Platform=x64` 替换为 `ARM64`。

