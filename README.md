<p align="center">
  <img alt="红果助理图标" src="docs/images/Icon.png" width="128" />
</p>

<h1 align="center">红果助理 (PhoenixReadCopilot)</h1>

<p align="center">
  <strong>红果助理</strong> 是 <a href="https://hongguoduanju.com/">红果短剧</a> 的第三方 Windows 桌面客户端，基于 WinUI 构建。
</p>

<p align="center">
  <a href="https://apps.microsoft.com/detail/9N2WRRN32KCT?launch=true&mode=full">
    <img alt="Microsoft Store 下载按钮" src="https://get.microsoft.com/images/zh-cn%20dark.svg" width="200" />
  </a>
</p>

<p align="center">
  <a href="#主要功能">主要功能</a> &nbsp;&bull;&nbsp;
  <a href="#下载安装">下载安装</a> &nbsp;&bull;&nbsp;
  <a href="#使用说明">使用说明</a> &nbsp;&bull;&nbsp;
  <a href="#应用截图">应用截图</a> &nbsp;&bull;&nbsp;
  <a href="#开发与构建">开发与构建</a> &nbsp;&bull;&nbsp;
  <a href="#隐私与开源协议">隐私与开源协议</a> &nbsp;&bull;&nbsp;
  <a href="#鸣谢">鸣谢</a>
</p>

---

## 主要功能

- **首页推荐与新剧发现** - 提供首页轮播、精选推荐与新剧上新分区，快速浏览热门短剧
- **排行榜与多维筛选** - 支持短剧排行榜与分类筛选，按题材、状态等维度精准查找剧集
- **上新日历与追剧预约** - 按时间线查看近期上新排期，支持一键预约新剧
- **沉浸式视频播放** - 支持视频播放、选集切换、倍速播放、独立窗口播放及播放进度同步
- **实时弹幕与评论互动** - 支持查看弹幕，浏览评论、点赞、收藏与稍后再看
- **个人空间与离线管理** - 集中管理关注、粉丝、历史记录、收藏夹、预约与本地下载/缓存内容
- **全站搜索与资讯阅读** - 支持关键词搜索短剧与相关内容，并提供文章资讯阅读页
- **现代 Fluent Design 界面** - 原生 WinUI 设计，支持云母（Mica）与亚克力（Acrylic）窗口材质、深浅色主题切换及多语言界面

## 下载安装

| 方式                | 链接                                                                                 | 说明                   |
| ------------------- | ------------------------------------------------------------------------------------ | ---------------------- |
| **Microsoft Store** | [前往商店获取](https://apps.microsoft.com/detail/9N2WRRN32KCT?launch=true&mode=full) | **推荐**，支持自动更新 |
| **GitHub Releases** | [查看发布版本](https://github.com/LanZhan-Harmony/PhoenixReadCopilot/releases)       | 提供安装包与免安装版本 |

### 系统要求与支持架构

- **操作系统**：Windows 10 (版本 2004 / Build 19041) 及以上，或 Windows 11
- **支持架构**：`x64`（推荐，适用于大多数 64 位 Windows 设备）、`ARM64`

## 使用说明

### 登录方式

红果助理支持**扫码登录（推荐）**与**验证码登录**。未登录状态下也可浏览首页推荐、排行榜、分类与部分公开内容；登录后可解锁个人空间、收藏、历史记录同步、剧集预约与完整互动功能。

## 应用截图

<div align="center">

|                                         |
| --------------------------------------- |
| ![预览图 1](docs/images/Preview1.png)   |
| ![预览图 2](docs/images/Preview2.png)   |
| ![预览图 3](docs/images/Preview3.png)   |
| ![预览图 4](docs/images/Preview4.png)   |
| ![预览图 5](docs/images/Preview5.png)   |
| ![预览图 6](docs/images/Preview6.png)   |
| ![预览图 7](docs/images/Preview7.png)   |
| ![预览图 8](docs/images/Preview8.png)   |
| ![预览图 9](docs/images/Preview9.png)   |
| ![预览图 10](docs/images/Preview10.png) |

</div>

## 开发与构建

在开发红果助理的过程中，项目抽离出了独立的红果 API 组件供其他开发者集成使用：

- **[PhoenixReadApi](https://github.com/LanZhan-Harmony/PhoenixReadApi)** - 红果助理与红果 API 交互的核心 .NET 包装库，基于 .NET 11，完整支持 Native AOT，便于移植与二次开发。

### 获取源码与编译

```powershell
git clone https://github.com/LanZhan-Harmony/PhoenixReadCopilot.git
cd PhoenixReadCopilot

# 编译项目 (Debug x64)
dotnet build src/Desktop/PhoenixReadCopilot/PhoenixReadCopilot.csproj -p:Platform=x64 -c Debug

# 运行应用
winapp run -p x64
```

更多关于环境配置、MSIX 打包与非打包发布的说明，请参阅 [贡献指南 (CONTRIBUTING.md)](CONTRIBUTING.md) 与 [开发规范 (AGENTS.md)](AGENTS.md)。

## 多语言支持

| 语言             | 语言代码 |
| ---------------- | :------: |
| 简体中文         | `zh-CN`  |
| 繁体中文（香港） | `zh-HK`  |
| 繁体中文（台湾） | `zh-TW`  |
| English          |   `en`   |

欢迎通过提交 Pull Request 协助完善或新增语言翻译。

## 隐私与开源协议

- **隐私政策**：请参阅 [PRIVACY](PRIVACY)（包含中文与英文版本）。
- **开源协议**：本项目基于 [GNU Affero General Public License v3.0 (AGPL-3.0)](LICENSE) 协议开源。

## Star 历史趋势

<a href="https://www.star-history.com/?repos=LanZhan-Harmony%2FPhoenixReadCopilot&type=date&legend=bottom-right">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://api.star-history.com/chart?repos=LanZhan-Harmony/PhoenixReadCopilot&type=date&theme=dark&legend=top-left" />
    <source media="(prefers-color-scheme: light)" srcset="https://api.star-history.com/chart?repos=LanZhan-Harmony/PhoenixReadCopilot&type=date&legend=top-left" />
    <img alt="Star History Chart" src="https://api.star-history.com/chart?repos=LanZhan-Harmony/PhoenixReadCopilot&type=date&legend=top-left" />
  </picture>
</a>

## 鸣谢

特别感谢以下开源项目与组件提供的灵感与技术支持：

- [哔哩助理 (Bili.Copilot)](https://github.com/Richasy/Bili.Copilot)
- [OpenHongGuo](https://github.com/beilunyang/openhongguo)
- [FFmpegInteropX](https://github.com/ffmpeginteropx/FFmpegInteropX)

