# SleekTrans

框选屏幕任意区域 → 离线翻译 → **译文原地覆盖在框选的那个区域上**。

热键按一下，拖一个框，译文直接盖在被框住的位置，不弹窗、不抢焦点、不遮挡其它地方。
全部在本地跑，断网可用。

![界面](docs/window.png)

## 它解决什么问题

玩没有官方中文的游戏 / 看生肉 / 读外语界面时，常见做法是切窗口、复制、粘贴到翻译网站——打断节奏。
SleekTrans 把这一圈压成一次框选：**按热键 → 拖框 → 译文盖回去 → 点一下屏幕消失**。

## 功能

- **热键框选**：默认 `Alt+Q`（备用 `Ctrl+Alt+T`），半透明遮罩上拖出矩形
- **原位覆盖**：译文只在框选区域内显示，自动缩字号，点击穿透，不挡住其它东西
- **离线 OCR**：RapidOcrNet（PP-OCRv5 det/cls + latin/japan 识别），中/英/日自动判语言
- **双层翻译**：
  - 英文：内置 38 万条英汉词典优先（0 ms），词典查不到再用模型
  - 日文：本地小模型优先，失败回退日中词表
  - 中文：直接原样返回，不做二次翻译
- **本地大模型**：LLamaSharp + Qwen2.5-1.5B-Instruct（GGUF，CPU 推理，进程优先级 BelowNormal）
- **托盘驻留**：左键唤回窗口，右键菜单（框选 / 显示主窗口 / 退出）
- **单实例**：重复启动只会把已有窗口叫出来

## 环境要求

- Windows 10 19041 或更高（x64）
- 自行编译需要 [.NET 10 SDK](https://dotnet.microsoft.com/download)
- 内存：不加载模型时约 120 MB；加载 1.5B 模型后约 1.2 GB

## 构建

```powershell
git clone <this repo>
cd SleekTrans

# 1. 取大模型（OCR 模型和词典已随仓库提供，只有 GGUF 需要下载，约 1.0 GB）
powershell -ExecutionPolicy Bypass -File scripts\download-models.ps1

# 2. 编译
dotnet build src\SleekTrans\SleekTrans.csproj -c Release

# 3. 发布成自包含目录
dotnet publish src\SleekTrans\SleekTrans.csproj -c Release -r win-x64 --self-contained true -o ..\dist
```

**注意：发布目录要放在普通路径**（例如 `C:\SleekTrans`）。放进带受限 ACL 的目录时进程拿到的是受限令牌，
`Shell_NotifyIcon` 会返回 `error=5`，托盘图标出不来。

## 使用

| 操作 | 说明 |
|---|---|
| `Alt+Q` / `Ctrl+Alt+T` | 开始框选 |
| 拖拽 | 框住要翻译的区域 |
| `Esc` 或 点一下屏幕 | 收起译文 |
| `Ctrl+Alt+Q` | 退出程序 |

配置在 `%APPDATA%\SleekTrans\config.json`（热键、翻译模式、线程数、预热开关等）。

## 目录

```
src/SleekTrans/
  Core/          AppHost（启动/热键/托盘/流水线）、OcrService、LocalTranslator、Translator、Config、Log
  Dictionaries/  TermDictionary（词表+改写）、WordDictionary（英汉）、JaDictionary（日中）、Transliterator
  Ui/            框选遮罩、覆盖层、点击穿透、托盘、主窗口、状态窗口
  Native/        Win32 P/Invoke、BitBlt 抓屏
  Diagnostics/   --selftest-* 自检（OCR / 翻译 / 端到端 / 热键 / 布局）
scripts/         模型下载
tools/           ECDICT / JMdict → TSV 的转换器（生成词典用）
```

## 已知限制

- 游戏必须是**无边框窗口化**；独占全屏下第三方覆盖层无法绘制
- 多显示器不同缩放比时，跨屏框选的坐标换算未充分测试
- 美术字（描边 logo、手写体）识别率低，这是传统 OCR 的边界
- 生僻专有名词可能被小模型翻错，词典命中率优先

## 数据集与第三方

- OCR：[RapidOcrNet](https://github.com/RapidAI/RapidOcrNet)（PP-OCRv5 模型）
- 推理：[LLamaSharp](https://github.com/SciSharp/LLamaSharp) + [llama.cpp](https://github.com/ggerganov/llama.cpp)
- 模型：Qwen2.5-1.5B-Instruct（Apache-2.0），GGUF 量化由社区提供
- 英汉词典：由 [ECDICT](https://github.com/skywind3000/ECDICT) 转换（MIT）
- 日中词表：由 [JMdict](https://www.edrdg.org/jmdict/j_jmdict.html) 转换（CC BY-SA 4.0，需署名）

OCR 模型与词典（`src/SleekTrans/models/`，约 25 MB）随仓库提供；
1.0 GB 的 GGUF 不进仓库，用 `scripts/download-models.ps1` 下载。

## 许可证

源代码采用 **MIT** 许可证，见 [LICENSE](LICENSE)。

### 例外：日中词典

`src/SleekTrans/models/dict/ja-zh.tsv` 由 **JMdict** 派生，遵循 **CC BY-SA 4.0**，
不适用 MIT 许可证，分发/修改该文件时请遵守 CC BY-SA 4.0。

- JMdict 版权归 [Electronic Dictionary Research and Development Group (EDRDG)](https://www.edrdg.org/jmdict/j_jmdict.html) 所有
- 许可证全文：https://creativecommons.org/licenses/by-sa/4.0/

### 第三方组件

| 组件 | 许可证 |
|---|---|
| [LLamaSharp](https://github.com/SciSharp/LLamaSharp) / [llama.cpp](https://github.com/ggerganov/llama.cpp) | MIT |
| [RapidOcrNet](https://github.com/RapidAI/RapidOcrNet) / PaddleOCR PP-OCRv5 模型 | Apache-2.0 |
| [Qwen2.5-1.5B-Instruct](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct) | Apache-2.0 |
| [ECDICT](https://github.com/skywind3000/ECDICT)（英汉词典来源） | MIT |
| [JMdict](https://www.edrdg.org/jmdict/j_jmdict.html)（日中词典来源） | CC BY-SA 4.0 |

## 下载：[SleekTrans v1.0.0 完整包（1.17 GB，含模型）](https://github.com/WillSSSSuperP/SleekTrans/releases/latest)
解压 → 双击 `SleekTrans.exe`，自动安装到 `C:\SleekTrans`。
