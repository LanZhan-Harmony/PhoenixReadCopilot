# ItemTemplate 卡片统一设计规范 (`Template.md`)

> 本文档梳理 `PhoenixReadCopilot` 中所有内容卡片 `*ItemTemplate.xaml`（排除 `RankActorItemTemplate`、`UserItemTemplate` 以及纯列表项 `DramaCreditItemTemplate`、`UserReviewItemTemplate`）的统一布局、属性命名与差异化规范。

---

## 1. 现状问题盘点

1. **封面四角位置不统一**：
   - `RankDramaItemTemplate` 将评分放在**右上角**，而其余短剧卡片均放在**右下角**。
   - `UserShortVideoItemTemplate` 将时长放在**右下角**，而 `SearchVideoItemTemplate`、`PlayerPlaylistShortVideoItemTemplate` 放在**左下角**。
   - `UserPostItemTemplate` 的 `CheckBox` 未使用 `GridViewCheckBoxStyle`，边距也与其他 `User*ItemTemplate`（`Margin="14,9,0,0"`）不一致。
2. **底部信息行与截断不统一**：
   - `SearchVideo`、`SearchDiscussion`、`CircleFeed`、`PlayerPlaylistShortVideo` 底部左侧使用 **18×18 `PersonPicture` + 作者名**，且外层使用水平 `StackPanel`（水平方向无限宽度），导致 `TextTrimming="CharacterEllipsis"` **无法生效**，长作者名会直接被裁剪或挤压右侧点赞数。
   - `UserShortVideo`、`UserPost` 底部左侧只有纯 `TextBlock`（无头像），右侧使用 `ThumbLike` 图标而非 `Heart`；`UserVideoAlbum` 仅有一行 `SecondaryText`。
3. **属性命名不统一**：
   - 分类字段混用 `Tag`、`Category`、`CategoryOrCount`；作者字段混用 `Author`、`AuthorName`、`Author.Name`。

---

## 2. 统一 ViewModel 属性命名规范

各业务专用 ItemViewModel（遵循 `AGENTS.md` 业务解耦原则，不共用大一统基类）在对外暴露给 XAML 绑定的属性命名上尽量保持一致：

| 属性名 | 适用类型 | 说明 |
| :--- | :--- | :--- |
| `Title` / `CoverUri` | 全部 | 标题与封面 `Uri` |
| `Tag` | 短剧、书籍、听书 | 统一由原 `Category` / `CategoryOrCount` 改名为 `Tag`；一般只取单一值（优先 `Category`，为空时取 `Tags.FirstOrDefault()`） |
| `Score` | 短剧、书籍、听书 | 评分（`> 0` 时在封面右下角显示红底评分徽章） |
| `PlayCount` | 短剧 | 播放量 |
| `LikeCount` | 短视频、合集、图文 | 点赞数 |
| `AuthorName` / `AuthorAvatarUrl` | 短视频、合集、图文、书籍、听书 | 作者名（书籍/听书仅需 `AuthorName`，短视频/合集/图文同时提供 `AuthorAvatarUrl`） |
| `BadgeText` | 全部带左下角徽章的卡片 | 封面左下角徽章文本（普通模式显示集数/时长/章节状态，历史模式显示进度） |
| `IsLocal` | `User*ItemViewModel` | 是否本地离线条目（控制右上角“本地”徽章） |

---

## 3. 统一卡片骨架与控件规范

所有网格内容卡片统一采用 `Button`（`Style="{StaticResource GridRepeaterItemStyle}"`）+ 两行 `Grid`：

- **Row 0 (`*`)**：封面区域（`CoverImage` `Margin="6"`、`CornerRadius="5"`）。
- **Row 1 (`70` / 含操作按钮时 `90`)**：信息区域（`Padding="10,0,10,8"`、`RowSpacing="6"`）。

### 3.1 封面四角职责规范

> **核心原则：封面左上角尽量留空，专用于多选 `CheckBox`。**

| 角落位置 | 统一职责 | 规范样式 | 特殊例外 |
| :--- | :--- | :--- | :--- |
| **左上角 (Top-Left)** | **默认留空**（仅 `User*` 可管理卡片放置批量选择 `CheckBox`） | `CheckBox` 使用 `Style="{StaticResource GridViewCheckBoxStyle}"`、`Margin="14,9,0,0"` | `RankDramaItemTemplate` 不可多选，保留作为**排名徽章** |
| **右上角 (Top-Right)** | **状态 / 属性徽章**（本地、预告、上线状态） | `Margin="12"`、`Padding="4"`、`Background="#B0000000"`、`CornerRadius="{StaticResource ControlCornerRadius}"`、`FontSize="11"` | `SearchDrama`、`PlayerRecommendedDrama` 为可点击的“预告” `Button` |
| **左下角 (Bottom-Left)** | **体量 / 时长 / 状态 / 历史进度** | `Margin="12"`、`Padding="4"`、`CornerRadius="{StaticResource ControlCornerRadius}"` | 书籍/听书通过不同背景色区分**小说 / 漫画 / 听书**；短视频/合集通过背景色区分类型 |
| **右下角 (Bottom-Right)** | **评分徽章** (`★ Score`) | `Margin="12"`、`Padding="4"`、`Background="#B0D32F2F"`、`CornerRadius="{StaticResource ControlCornerRadius}"` | `Score > 0` 时显示；无评分数据时自动隐藏 |

### 3.2 头像 + 作者名布局规范（修复截断失效）

禁止使用水平 `StackPanel` 包裹 `PersonPicture` 与作者名 `TextBlock`，统一改用两列 `Grid`：

```xml
<Grid Grid.Column="0" ColumnSpacing="6">
    <Grid.ColumnDefinitions>
        <ColumnDefinition Width="Auto"/>
        <ColumnDefinition Width="*"/>
    </Grid.ColumnDefinitions>
    <PersonPicture Grid.Column="0"
                   Width="18"
                   Height="18"
                   DisplayName="{x:Bind AuthorName}"
                   ProfilePicture="{x:Bind cvt:Converter.StringToBitmap(AuthorAvatarUrl, 18)}"/>
    <TextBlock Grid.Column="1"
               VerticalAlignment="Center"
               FontSize="11"
               Foreground="{ThemeResource TextFillColorSecondaryBrush}"
               Text="{x:Bind AuthorName}"
               TextTrimming="CharacterEllipsis"
               ToolTipService.ToolTip="{x:Bind AuthorName}"/>
</Grid>
```

---

## 4. 分内容大类底部信息行与角标规范

标题下方统一为左右两栏 `Grid`（`ColumnSpacing="8"` 或 `"12"`，`Width="*"` + `Width="Auto"`）：

### 4.1 短剧类 (`Drama`)
- **左下角**：总集数（`79集`）；历史模式显示 `1集/79集`。
- **右下角**：评分（`★ 9.2`）。
- **标题下方**：左侧 `Tag`（`IconTextBlock` `Symbol="Tag"`），右侧 `PlayCount`（`Symbol="PlayCircle"`）。
- **特殊性**：含预约功能的模板（`SearchDrama`、`PlayerRecommendedDrama`、`CalendarDrama`、`UserReservationDrama`）在未上线或预约场景下保留底部操作按钮。

### 4.2 短视频 / 视频合集 / 图文类 (`ShortVideo` / `VideoAlbum` / `Post`)
- **左下角**：
  - `ShortVideo`：时长（`02:59`）；历史模式显示 `00:01/02:59`。
  - `VideoAlbum`：集数（`20集`）；历史模式显示 `1集/20集`。
  - `Post`：留空。
- **右下角**：留空（此类无评分）。
- **标题下方**：左侧使用 **两列 `Grid`（18×18 `PersonPicture` + `AuthorName`）**，右侧 `LikeCount`（`IconTextBlock` `Symbol="Heart"`）。

### 4.3 书籍 / 听书类 (`Book` / `Audiobook`)
- **左下角（用背景色区分小说 / 漫画 / 听书，不再显示文字类型角标）**：
  - **普通模式**：显示章节/话数与连载状态，例如 `"100章 • 已完结"`（小说/听书）、`"100话 • 连载中"`（漫画）；无章节数时仅显示连载状态。
  - **历史模式**：显示阅读/收听进度与总章数（或更新状态），例如 `"1章/100章"`、`"1章/更新至100章"`、`"1话/100话"`。
- **右上角**：`UserBookItemTemplate` / `UserAudiobookItemTemplate` 在 `IsLocal == true` 时显示“本地”徽章。
- **右下角**：评分（`★ Score`，有评分时显示）。
- **标题下方**：
  - **左侧**：直接显示 `AuthorName` 纯文本（**不需要 `PersonPicture`**，`TextTrimming="CharacterEllipsis"`）。
  - **右侧**：显示 `Tag`（`IconTextBlock` `Symbol="Tag"`，`Visibility="{x:Bind cvt:Converter.StringToVisibility(Tag)}"`）。

---

## 5. 全模板差异化矩阵

| 类别 | 模板名称 | 左上角 | 右上角 | 左下角 | 右下角 | 标题下方（左 / 右） | 专属特殊性 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **短剧** | `RecommendedDramaItemTemplate` | — | — | 集数 (`79集`) | 评分 (`★ 9.2`) | `Tag` / `PlayCount` | 首页推荐、上新标准卡片 |
| **短剧** | `FilterDramaItemTemplate` | — | — | 集数 (`79集`) | 评分 (`★ 9.2`) | `Tag` / `PlayCount` | 筛选结果标准卡片 |
| **短剧** | `RankDramaItemTemplate` | **排名** (`1`) | — | 集数 (`79集`) | 评分 (`★ 9.2`) | `Tag` / `PlayCount` | 评分移至右下，左上专属放排名 |
| **短剧** | `SearchDramaItemTemplate` | — | **预告**按钮 (`HasTrailers`) | 集数 (`79集`) | 评分 (`★ 9.2`) | `Tag` / `PlayCount`（未上线换**预约按钮**） | 支持未上线预约与预告播放 |
| **短剧** | `PlayerRecommendedDramaItemTemplate` | — | **预告**按钮 (`HasTrailers`) | 集数 (`79集`) | 评分 (`★ 9.2`) | `Tag` / `PlayCount`（未上线换**预约按钮**） | 紧凑版 (`Row 1 Height=65`) |
| **短剧** | `CalendarDramaItemTemplate` | — | **上线状态 / 预告** (`OnlineStatusText`) | 集数 | 评分 | `Tag` + 底部**播放/预约按钮** | `Row 1 Height=90` |
| **短剧** | `UserReservationDramaItemTemplate` | `CheckBox` | **上线状态 / 预告** (`OnlineStatusText`) | 集数 | 评分 | `Tag` + 底部**预约按钮** | `Row 1 Height=90`，支持多选与删除 |
| **短剧** | `UserDramaItemTemplate` | `CheckBox` | **本地** (`IsLocal`) | 集数 / **历史进度 (`1集/79集`)** | 评分 | `Tag` / `PlayCount` | 历史/收藏/稍后再看/点赞/下载/作品 |
| **短视频** | `SearchVideoItemTemplate` | — | — | 时长 / 合集集数（按类型着色） | — | `Grid(Avatar+AuthorName)` / `Heart` + `LikeCount` | 混排 `ShortVideo` 与 `VideoAlbum` |
| **短视频** | `UserShortVideoItemTemplate` | `CheckBox` | **本地** (`IsLocal`) | 时长 / **历史进度 (`00:01/02:59`)** | — | `Grid(Avatar+AuthorName)` / `Heart` + `LikeCount` | 时长移至左下；点击续播并加后续列表 |
| **短视频** | `PlayerPlaylistShortVideoItemTemplate` | — | — | 时长 (`02:59`) | — | `Grid(Avatar+AuthorName)` / `Heart` + `LikeCount` | 整卡**当前播放高亮边框** (`Grid.RowSpan="2"`) |
| **合集** | `UserVideoAlbumItemTemplate` | `CheckBox` | **本地** (`IsLocal`) | 集数 / **历史进度 (`1集/20集`)** | — | `Grid(Avatar+AuthorName)` / `Heart` + `LikeCount` | 统一作者头像与点赞数 |
| **图文** | `SearchDiscussionItemTemplate` | — | — | — | — | `Grid(Avatar+AuthorName)` / `Heart` + `LikeCount` | 搜索讨论卡片 |
| **图文** | `CircleFeedItemTemplate` | — | — | — | — | `Grid(Avatar+AuthorName)` / `Heart` + `LikeCount` | 支持点击进入图文或红果圈短视频 |
| **图文** | `UserPostItemTemplate` | `CheckBox` | **本地** (`IsLocal`) | — | — | `Grid(Avatar+AuthorName)` / `Heart` + `LikeCount` | 统一 `GridViewCheckBoxStyle` 与作者头像 |
| **书籍** | `SearchBookItemTemplate` | — | — | `100章 • 已完结` / `100话 • 连载中`（按小说/漫画着色） | 评分 (`Score`) | `AuthorName` / `Tag` | 无 `PersonPicture`，左下角颜色区分小说与漫画 |
| **书籍** | `UserBookItemTemplate` | `CheckBox` | **本地** (`IsLocal`) | 章节状态 / **历史进度 (`1章/100章`、`1话/100话`)**（按小说/漫画着色） | 评分 (`Score`) | `AuthorName` / `Tag` | 无 `PersonPicture`，左下角颜色区分小说与漫画 |
| **听书** | `SearchAudiobookItemTemplate` | — | — | `100章 • 已完结`（听书专用色） | 评分 (`Score`) | `AuthorName` / `Tag` | 无 `PersonPicture` |
| **听书** | `UserAudiobookItemTemplate` | `CheckBox` | **本地** (`IsLocal`) | 章节状态 / **历史进度 (`1章/100章`)**（听书专用色） | 评分 (`Score`) | `AuthorName` / `Tag` | 无 `PersonPicture` |

---

## 6. 排除项说明

以下模板不属于通用内容网格卡片，保持各自独立布局，不纳入本次卡片四角规范：
- `RankActorItemTemplate`：演职员榜单卡片。
- `UserItemTemplate`：用户搜索/关注/粉丝列表卡片。
- `DramaCreditItemTemplate`：播放器演职人员列表项。
- `UserReviewItemTemplate`：用户剧评文本卡片。
