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

## 2. 编译 (Build)

本项目包含 `x64` / `ARM64` 多平台配置，日常编译与调试时**建议显式指定 `Platform=x64`** 以获得最快的构建速度：

```powershell
# 编译 Debug (x64)
dotnet build src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -p:Platform=x64 -c Debug

# 编译 Release (x64)
dotnet build src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -p:Platform=x64 -c Release
```

---

## 3. 运行与调试 (Run)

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

## 4. 发布 (Publish)

主工程已默认开启 Native AOT（`<PublishAot>true</PublishAot>`）与 Windows App SDK 自包含（`<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>`），支持 **MSIX 打包** 与 **非打包（绿色免安装）** 两种发布方式。

> [!NOTE]
> 发布前如需修改版本号，请更新 `src/Desktop/PhoenixReadCopilot/Package.appxmanifest` 中的 `<Identity Version="..." />`。

### 4.1 打包发布 (MSIX)

使用命令行生成 `.msix` 安装包（x64）：

```powershell
dotnet build src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -c Release -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true
```

- 也可以在 Visual Studio 中右键 `PhoenixReadCopilot` 项目 -> **打包和发布** -> **创建应用包**。
- **输出位置**：`src/Desktop/PhoenixReadCopilot/AppPackages/`
- 如需打包 `ARM64`，将 `-p:Platform=x64` 替换为 `ARM64`。

### 4.2 不打包发布 (Unpackaged)

使用命令行生成非打包目录版本（x64）：

```powershell
dotnet publish src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -c Release -p:Platform=x64 -p:WindowsPackageType=None -p:DebugType=none
```

- **参数说明**：
  - `-p:WindowsPackageType=None`：关闭 MSIX 打包，切换为非打包运行时资源。
  - `-p:DebugType=none`：不生成本地符号。
- **输出位置**：`src/Desktop/PhoenixReadCopilot/bin/Release/net11.0-windows10.0.26100.0/win-x64/publish/`
- 如需发布 `ARM64`，将 `-p:Platform=x64` 替换为 `ARM64`。

