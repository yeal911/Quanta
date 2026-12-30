# Quanta - Windows 快速启动器

<p align="center">
  <b>中文</b> | <a href="README_EN.md">English</a> | <a href="README_ES.md">Español</a> | <a href="README_JA.md">日本語</a> | <a href="README_KO.md">한국어</a> | <a href="README_FR.md">Français</a> | <a href="README_DE.md">Deutsch</a> | <a href="README_PT.md">Português</a> | <a href="README_RU.md">Русский</a> | <a href="README_IT.md">Italiano</a> | <a href="README_AR.md">العربية</a>
</p>

<p align="center">
  <img src="Resources\imgs\quanta.ico" width="64" alt="Quanta"/>
</p>

<p align="center">
  一款轻量级 Windows 快速启动器，全局快捷键唤出，模糊搜索，秒级执行。
</p>

---

## 功能特性

### 核心功能

- **全局快捷键** - 默认 `Alt+R`，可在设置中自定义
- **模糊搜索** - 关键字 / 名称 / 描述智能匹配，支持前缀模糊（输入 `rec` 自动匹配 `record`）
- **分组排序** - 结果按类别分组，组内按匹配度降序排列
- **自定义命令** - 支持 Url、Program、Shell、Directory、Calculator 五种类型
- **参数模式** - 按 `Tab` 进入参数输入（如 `g > rust` 执行 Google 搜索）
- **Ctrl+数字** - `Ctrl+1~9` 快速执行对应序号命令
- **失焦自动隐藏** - 点击其他窗口即自动收起

---

## 内置命令

所有内置命令支持模糊搜索匹配。

### 命令行工具

| 关键字 | 说明 |
|--------|------|
| `cmd` | 打开命令提示符 |
| `powershell` | 打开 PowerShell |

### 应用

| 关键字 | 说明 |
|--------|------|
| `notepad` | 记事本 |
| `calc` | Windows 计算器 |
| `mspaint` | 画图 |
| `explorer` | 资源管理器 |
| `winrecord` | Windows 内置录音机 |

### 系统管理

| 关键字 | 说明 |
|--------|------|
| `taskmgr` | 任务管理器 |
| `devmgmt` | 设备管理器 |
| `services` | 服务管理 |
| `regedit` | 注册表编辑器 |
| `control` | 控制面板 |
| `emptybin` | 清空回收站 |

### 网络诊断

| 关键字 | 说明 |
|--------|------|
| `ipconfig` | 查看 IP 配置 |
| `ping` | Ping（在 PowerShell 中运行） |
| `tracert` | 路由追踪 |
| `nslookup` | DNS 查询 |
| `netstat` | 查看网络连接状态 |

### 电源管理

| 关键字 | 说明 |
|--------|------|
| `lock` | 锁定屏幕 |
| `shutdown` | 10 秒后关机 |
| `restart` | 10 秒后重启 |
| `sleep` | 进入睡眠状态 |

### 特色功能

| 关键字 | 说明 |
|--------|------|
| `record` | 启动 Quanta 录音功能 |
| `clip` | 搜索剪贴板历史记录 |

### Quanta 系统命令

| 关键字 | 说明 |
|--------|------|
| `setting` | 打开设置界面 |
| `about` | 关于程序 |
| `exit` | 退出程序 |
| `english` | 切换界面语言为英文 |
| `chinese` | 切换界面语言为中文 |
| `spanish` | 切换界面语言为西班牙语 |

---

## 智能输入

无需选择命令，直接在搜索框输入，实时识别并展示结果。

### 数学计算

直接输入数学表达式即可计算：

```
2+2*3         → 8
(100-32)/1.8  → 37.7777777777778
2^10          → 1024
15%4          → 3
-5+2          → -3
2^-3          → 0.125
2^3^2         → 512
abs(-3.5)     → 3.5
sqrt(81)      → 9
sin(rad(30))  → 0.5
```

支持：
- 基础运算：`+ - * / % ^`（括号、浮点数、一元正负号）
- P1 常用函数：`abs` `sign` `floor` `ceil` `round` `min` `max`
- P2 常用函数：`sqrt` `log` `log10` `sin` `cos` `tan` `asin` `acos` `atan`
- 角度转换：`rad(x)`（角度→弧度）、`deg(x)`（弧度→角度）
- 常量：`pi`、`e`
- 科学计数法：如 `1e-3`

运算优先级：`^`（幂）> `* / %` > `+ -`；幂运算为右结合（如 `2^3^2 = 2^(3^2)`）。

### 单位转换

格式：`数值 源单位 to 目标单位`

```
100 km to miles    → 62.14 miles
100 c to f         → 212 f
30 f to c          → -1.11 c
1 kg to lbs        → 2.2 lbs
500 g to oz        → 17.64 oz
1 gallon to l      → 3.79 l
1 acre to m2       → 4046.86 m2
```

支持类别包括长度、重量、速度、温度、面积和体积。

### 汇率转换

格式：`数值 源货币 to 目标货币`（需在设置中配置 API Key）

```
100 usd to cny     → ¥736.50 CNY
1000 cny to jpy    → ¥20,500 JPY
50 eur to gbp      → £42.30 GBP
```

支持 40+ 种货币，汇率数据本地缓存（可设置缓存时长，默认 1 小时）。

### 颜色转换

支持 HEX、RGB、HSL 三种格式互转，并显示颜色预览：

```
#E67E22            → rgb(230,126,34)  hsl(28,80%,52%)
rgb(230,126,34)    → #E67E22  hsl(28,80%,52%)
hsl(28,79%,52%)    → #E57E24  rgb(229,126,36)
255,165,0          → #FFA500  hsl(39,100%,50%)
```

### 文本工具

| 前缀 | 功能 | 示例 |
|------|------|------|
| `base64 文本` | Base64 编码 | `base64 hello` → `aGVsbG8=` |
| `base64d 文本` | Base64 解码 | `base64d aGVsbG8=` → `hello` |
| `md5 文本` | MD5 哈希 | `md5 hello` → `5d41402a...` |
| `sha256 文本` | SHA-256 哈希 | `sha256 hello` → `2cf24dba...` |
| `url 文本` | URL 编码 / 自动解码 | `url hello world` → `hello%20world` |
| `json JSON字符串` | JSON 格式化美化 | `json {"a":1}` → 格式化输出 |

### Google 搜索

格式：`g 关键词`

```
g rust programming  → 在浏览器打开 Google 搜索
```

### PowerShell 执行

前缀 `>` 直接执行 PowerShell 命令：

```
> Get-Process      → 显示所有进程
> dir C:\          → 列出 C 盘文件
```

### 二维码生成

输入 `qr 文本` 预览二维码。未匹配其他工具的长文本也会触发预览，默认阈值为 20 个字符。按 Enter 才会生成并复制大图。

```
qr https://github.com/yeal911/Quanta
```

---

## 录音功能

输入 `record` 启动录音面板：

- **音源**：麦克风 / 扬声器（系统音频）/ 麦克风 + 扬声器
- **格式**：m4a（AAC）/ mp3
- **码率**：32 / 64 / 96 / 128 / 160 kbps
- **声道**：单声道 / 立体声
- **操作**：开始 → 暂停 / 恢复 → 停止，录音文件保存到指定目录
- 开始前用下拉框选择参数。录音时退出可选择继续录音或保存后退出。

---

## 剪贴板历史

输入 `clip` 或 `clip 关键字` 搜索剪贴板历史：

- 自动记录复制到剪贴板的文本，最多保存 50 条
- 支持关键字过滤，显示最近 20 条
- 点击结果自动复制到剪贴板
- 默认仅本次会话。设置里可暂停、清空（含旧版文件）、调整保留天数，或启用 Windows 当前账户加密保存。Enter 仅复制，Shift+Enter 尝试粘贴到原输入控件，Del 删除单条。

---

## 界面与体验

- **明暗主题** - 浅色、深色或跟随系统，配置自动保存
- **多语言** - 支持 11 种语言，切换即时生效
- **系统托盘** - 最小化驻留托盘，右键菜单快速操作
- **开机自启** - 设置中一键开启
- **Toast 通知** - 操作成功 / 失败即时反馈

---

## 快速开始

### 环境要求

- Windows 10 / 11（x64）
- [.NET 8.0 Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

### 运行程序

```bash
dotnet run
```

### 发布单文件

```bash
dotnet publish -c Release -r win-x64 --self-contained false
```

---

## 快捷键

| 快捷键 | 功能 |
|--------|------|
| `Alt+R` | 唤出 / 隐藏主窗口 |
| `Enter` | 执行选中命令 |
| `Tab` | 进入参数模式 |
| `Esc` | 退出参数模式 / 隐藏窗口 |
| `↑` / `↓` | 上 / 下移动选择 |
| `Ctrl+1~9` | 快速执行对应序号命令 |
| `Backspace` | 参数模式下退回普通搜索 |

---

## 操作与隐私

- 完整输入 shutdown、restart、sleep、lock 或 emptybin 后还需确认，默认取消。关机与重启可在 10 秒内中止。此保护针对内置操作，自定义脚本和 PowerShell 仍会执行你输入的指令。
- Ctrl+, 打开设置。Ctrl+E 展开或收起长文本。网址命令可用空格或 Tab 传参。Tab 锁定高亮项，Esc 返回原查询。命令预览只展示替换后的示例，不启动进程。
- 主列表使用 Ctrl+1 至 Ctrl+9。窗口结果按 Enter 切换，Shift+Enter 尝试再启动应用，是否打开新窗口取决于应用自身。
- 计算和换算按 Enter 复制纯数值，Shift+Enter 复制带单位的换算结果。log 为自然对数，log10 为常用对数。gallon 按美制液量加仑计算。
- 开始菜单索引包含个人及公共 Programs 目录下的快捷方式，各最多 5000 项，缓存 120 秒。文件搜索默认查桌面和下载目录，每个目录最多 300 个文件，缓存 10 秒。可在设置中调整范围、关闭开始菜单搜索或中文拼音首字母匹配。
- 剪贴板历史默认仅在内存中，最多 50 条，每条最多 65536 个 UTF-16 代码单元。主动粘贴仅向唤出前的同一焦点控件发送 WM_PASTE。若应用不支持该消息，仍可手动粘贴。原有 clipboard_history.json 不加载、不自动删除，清空历史会一并删除它。
- 明暗主题可跟随 Windows。通用设置还可减弱动画。Windows CI 可下载四个界面的明暗主题截图，验证方式见 [体验验收](docs/Experience-QA.md)。

## 命令管理

在设置界面（`setting` 命令或右键托盘）的「命令管理」选项卡中：

- 表格内直接编辑关键字、名称、类型、路径
- 可填写别名、参数并置顶。修改、导入和删除在点击保存或 Ctrl+S 后生效，保存前可撤销删除。支持 JSON 导出。

### 命令类型

| 类型 | 说明 | 示例 |
|------|------|------|
| `Url` | 浏览器打开网址（支持 `{param}` 参数） | `https://google.com/search?q={param}` |
| `Program` | 启动程序 | `notepad.exe` |
| `Shell` | 在 cmd 中执行命令 | `ping {param}` |
| `Directory` | 资源管理器打开文件夹 | `C:\Users\Public` |
| `Calculator` | 计算表达式 | `{param}` |

---

## 设置

| 设置项 | 说明 |
|--------|------|
| 快捷键 | 自定义全局热键（默认 `Alt+R`） |
| 主题 | Light / Dark / System |
| 语言 | 11 种语言，切换后即时生效 |
| 开机启动 | 开机自动运行 |
| 最多显示 | 搜索结果数量限制 |
| 长文本转二维码 | 触发二维码生成的字符数阈值 |
| 汇率 API Key | exchangerate-api.com 的 API Key |
| 汇率缓存时长 | 缓存有效期（小时），超出后重新调用接口 |
| 录音音源 | 麦克风 / 扬声器 / 两者 |
| 录音格式 | m4a / mp3 |
| 录音码率 | 32 / 64 / 96 / 128 / 160 kbps |
| 录音声道 | 单声道 / 立体声 |
| 录音输出路径 | 录音文件保存目录 |

---

## 技术架构

### 项目结构

```
Quanta/
├── App.xaml / App.xaml.cs          # 入口，托盘、主题、生命周期
├── Views/                           # 视图层
│   ├── MainWindow.xaml              # 主搜索窗口
│   ├── RecordingOverlayWindow.xaml  # 录音悬浮窗
│   └── CommandSettingsWindow.xaml   # 设置窗口（含 5 个 partial 文件）
├── Domain/
│   ├── Search/                      # 搜索引擎、Provider、结果类型
│   │   ├── SearchEngine.cs
│   │   ├── ExchangeRateService.cs
│   │   ├── ApplicationSearchProvider.cs
│   │   ├── FileSearchProvider.cs
│   │   └── RecentFileSearchProvider.cs
│   └── Commands/                    # 命令路由、各类 Handler
│       ├── CommandRouter.cs
│       └── CommandHandlers.cs
├── Core/
│   ├── Config/                      # AppConfig、ConfigLoader
│   └── Services/                    # RecordingService、ToastService
├── Infrastructure/
│   ├── System/                      # 剪贴板历史、窗口管理
│   └── Logging/                     # 日志
├── Presentation/
│   └── Helpers/                     # LocalizationService
└── Resources/
    └── Themes/                      # LightTheme.xaml、DarkTheme.xaml
```

### 技术栈

| 项目 | 技术 |
|------|------|
| 框架 | .NET 8.0 / WPF |
| 架构 | MVVM（CommunityToolkit.Mvvm） |
| 语言 | C# |
| 录音 | NAudio（WASAPI） |
| 二维码 | QRCoder |
| 汇率 | exchangerate-api.com |

---

## 作者

**yeal911** · yeal91117@gmail.com

## 许可证

MIT License
