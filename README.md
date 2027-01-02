<p align="center">
  <img alt="红果助理图标" src="docs/images/Icon.png" width="128" />
</p>

<h1 align="center">红果助理</h1>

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
  <a href="#社区与推荐">社区与推荐</a> &nbsp;&bull;&nbsp;
  <a href="#应用界面">应用界面</a> &nbsp;&bull;&nbsp;
  <a href="#开发与构建">开发与构建</a> &nbsp;&bull;&nbsp;
  <a href="#鸣谢">鸣谢</a>
</p>

---

## 主要功能

- **内容发现与浏览** - 覆盖短剧、小说、漫画、有声书及图文资讯；提供首页推荐、排行榜、多维筛选、上新日历与追剧预约，以及全站关键词搜索
- **视频播放与互动** - 基于 **mpv** 播放引擎，支持硬件解码、选集切换、倍速播放、独立窗口、进度同步及无痕播放；支持实时弹幕、评论、点赞、收藏与稍后再看
- **小说、漫画与有声书** - 提供小说阅读、漫画浏览与有声书播放体验，支持发现推荐、阅读/播放设置与系统媒体控制（SMTC）
- **个人空间与离线下载** - 集中管理关注、粉丝、历史记录、收藏夹与预约，支持短剧、合集、短视频、图文、小说、漫画、有声书的本地下载与缓存管理
- **界面与定制** - 采用原生 WinUI Fluent Design，支持云母/亚克力材质与深浅色主题切换，并提供 AI 内容过滤

## 下载安装

| 方式                | 链接                                                                                 | 说明                                   |
| ------------------- | ------------------------------------------------------------------------------------ | -------------------------------------- |
| **Microsoft Store** | [前往商店获取](https://apps.microsoft.com/detail/9N2WRRN32KCT?launch=true&mode=full) | 支持自动更新                           |
| **GitHub Releases** | [查看发布版本](https://github.com/LanZhan-Harmony/PhoenixReadCopilot/releases)       | 提供 MSIX 打包版与绿色便携版（免安装） |

### 系统要求与支持架构

- **操作系统**：Windows 10 (版本 2004 / Build 19041) 及以上，或 Windows 11
- **支持架构**：`x64`（适用于绝大多数用户的设备）、`ARM64`（适用于 Windows on Arm64 设备，如 MateBook E Go）

## 使用说明

### 登录方式

红果助理支持**扫码登录（推荐）**与**验证码登录**。未登录状态下也可使用除互动外的其他所有内容。

## 注意

### 关于本应用

- 本应用处于预览体验阶段，可能存在一些 bug。
- 红果接口可能会发生变动或风控，导致部分功能暂时不可用。

### 问题与解决方案

- **搜索不到 AI 短剧**：请在设置中关闭“尽量不展示AI内容”选项。
- **验证码无法登录**：新设备可能触发风控，建议改用扫码登录。
- **安装后应用打不开**：请尝试重启电脑。若问题依旧，请卸载并重新安装。如仍无法解决，欢迎提交 [Issue](https://github.com/LanZhan-Harmony/PhoenixReadCopilot/issues)。
- **打开时提示文件系统错误 (12007)**：请确保网络连接正常，卸载后重新安装即可。
- **应用频繁崩溃或无法播放视频**：请提交 [Issue](https://github.com/LanZhan-Harmony/PhoenixReadCopilot/issues) 。
- **界面没有毛玻璃/透明效果**：
  1. 请在系统设置中开启： **个性化 > 颜色 > 透明效果**，并关闭系统的“省电模式”，随后重启播放器。
  2. 在播放器设置中，将“窗口材质”更改为 **桌面亚克力、基础亚克力或薄亚克力**，并适当调低不透明度。

## 社区与推荐

- **交流群** - [QQ群](https://qm.qq.com/q/B42ImMNgEq) (1130365148)

## 应用界面

![预览图 1](docs/images/Preview1.png)  
![预览图 2](docs/images/Preview2.png)  
![预览图 3](docs/images/Preview3.png)  
![预览图 4](docs/images/Preview4.png)  
![预览图 5](docs/images/Preview5.png)  
![预览图 6](docs/images/Preview6.png)  
![预览图 7](docs/images/Preview7.png)  
![预览图 8](docs/images/Preview8.png)  
![预览图 9](docs/images/Preview9.png)  
![预览图 10](docs/images/Preview10.png)

## 开发与构建

在开发红果助理的过程中，项目抽离出了独立的红果 API 组件供其他开发者集成使用：

- **[PhoenixReadApi](https://github.com/LanZhan-Harmony/PhoenixReadApi)** - 红果助理与红果 API 交互的核心 .NET 包装库，基于 .NET 11，完整支持 Native AOT，便于移植与二次开发。

### 获取源码与编译

请参阅 [贡献指南 (CONTRIBUTING.md)](CONTRIBUTING.md)。

## 多语言支持

| 语言             | 语言代码 |
| ---------------- | :------: |
| 简体中文         | `zh-CN`  |
| 繁体中文（香港） | `zh-HK`  |
| 繁体中文（台湾） | `zh-TW`  |
| English          |   `en`   |

欢迎通过提交 Pull Request 协助完善或新增语言翻译。

## 鸣谢

特别感谢以下开源项目与组件提供的灵感与技术支持：

- [哔哩助理](https://github.com/Richasy/Bili.Copilot)
- [OpenHongGuo](https://github.com/beilunyang/openhongguo)
- [mpv](https://github.com/mpv-player/mpv)

