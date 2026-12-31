# dsh-screenshot

给 [DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness) Web UI 用的 Windows 截图插件。

输入框里的模型选择器旁边会多一个小按钮：**只描边、不填色的张开小剪刀图标**。点它会先弹出「截图方式」菜单——
**保留当前界面**或**不保留当前界面**；选好后直接在冻结画面上拖框选区，可以像微信截图那样画矩形、画圈（椭圆）、
箭头、自由画笔和写文字，画完还能拖动图形或文字调整位置。确认后，编辑好的 PNG 会**自动作为待发送附件进入聊天输入框草稿**，不点发送就不会发出去。

[English](README.md) | 中文

> **平台：** 仅 Windows 10/11。抓屏、遮罩和标注由系统自带的 Windows PowerShell 5.1 驱动 GDI+ / WinForms 完成。

## 功能

- **两种截图方式，每次点按钮都让你选**
  - **保留当前界面**：把当前 DSH 窗口一起留在画面里，适合截对话本身，或截带界面上下文的画面。
  - **不保留当前界面（默认）**：截图期间暂时隐藏 DSH 窗口，截取它后面的桌面或其他窗口，截完自动恢复窗口。
  - 菜单里带 ✓ 的是上次使用的选项；切换后记在本地设置里。这次选哪个，只影响这一次截图。
- **微信风格的基础标注**
  - 工具：矩形、椭圆（可以画正圆、圈重点）、箭头、自由画笔、文字 `T`，以及移动 `✥`。
  - 移动：选 `✥` 后在选区内按住已画好的图形或文字拖动即可换位置；矩形、椭圆、箭头、画笔和文字都支持，移出选区时会被轻轻拦在边界内。
  - 颜色：红（默认）、橙黄、绿、蓝、白，共 5 种；新画的标注使用当前颜色。
  - 撤销：工具栏的 ↶ 或 `Ctrl+Z`，每次撤销最后一笔（也包括文字）。
  - 选区左上角实时显示尺寸；工具栏会自动贴近选区下方或上方，不会跑到屏幕外。
- **截图自动进聊天框**
  - 确认后生成带标注的 PNG，以 `screenshot-YYYYMMDD-HHmmss.png` 作为待发送附件放进当前输入框草稿，和拖放图片走同一条附件上传/预览路径。
  - 不自动发送；可以继续输入问题再一起发送。输入框当前不接受附件时（例如正在生成回复），图片不会凭空出现。
- **安全兜底**
  - 取消、按 `Esc`、右键或超时都会退出选区并恢复窗口（仅不保留模式会隐藏窗口）。
  - 原生 helper 在 `finally` 中有恢复逻辑；Host 在超时/异常退出时还会再调独立的 `restore.ps1` 按窗口句柄兜底。
  - 出错时按钮变红并弹出错误气泡约 6 秒；不会把上一张旧图当新截图塞进输入框。

## 用法

1. 打开任意会话，点输入栏右下角、模型选择器左边的**描边小剪刀按钮**。
2. 在弹出的小卡片里选择：
   - **保留当前界面**：直接截当前画面，DSH 窗口在截图里可见；
   - **不保留当前界面**：DSH 窗口先隐藏，屏幕上留下桌面和其他程序。
3. 屏幕先被冻结并盖上一层暗色遮罩，顶部提示「拖动鼠标选择截图区域 · Esc 取消 · 右键取消」。
4. 按住鼠标左键拖出一个矩形区域后松手，选区保持不动并进入编辑状态，左上角显示 `宽 × 高`，旁边出现标注工具栏。
5. 用工具栏标注：
   - 点 **▭ / ◯ / ↗ / ✎ / T / ✥** 切换矩形、椭圆、箭头、自由画笔、文字和移动；
   - 点色块切换标注颜色；
   - 选 `T` 后在选区内单击，直接输入文字。`Enter` 或点别处会提交这段文字，接着可以继续输入下一段；空白文字会自动丢弃。
   - 画错了按 `Ctrl+Z` 或点 ↶ 撤销。
   - 想挪动已经画好的内容：选 `✥`，在选区内拖住任一图形、画笔笔迹或文字（鼠标悬停时会变成四向移动指针）拖到新位置。被选中的标记会显示一圈虚线选框，确认导出时选框本身不会画进图片。
6. 点 **✓** 或按 `Enter` 完成并生成截图；点 **✕**、按 `Esc` 或右键取消。
   - 正在输入文字时，`Enter` 先提交文字、`Esc` 先放弃这段文字；再按一次才是确认/取消整张截图。
7. 不保留模式下 DSH 窗口自动回到前台；保留模式下窗口一直都在。截图缩略图出现在输入框里，后面补上问题再发送即可。

## 环境要求

- Windows 10 或 11
- 带 Web UI 的 DeepSeek Harness **0.4.0-rc.2 及以上（0.4.x）**（桌面应用或 `dsh web` 均可；`package.json` 的 `engines.dsh` 声明为 `^0.4.0-rc.2`，已在 Windows 桌面版 DSH 0.4.0-rc.2 的实际界面里验证）
- 通过 DSH 插件管理器安装时，`PATH` 上需要 `pnpm`（DSH 安装器内部使用）
- 插件本身没有 npm 依赖、没有构建步骤；运行时用系统自带的 Windows PowerShell 5.1

## 安装

本仓库的 `main` 分支就是可安装的源码（`package.json` 版本 `0.5.0`，包名 `@local/dsh-screenshot`）。先克隆到本地，再在 DSH 会话里用插件管理器安装这个目录：

```powershell
git clone https://github.com/EAMZ3K/dsh-screenshot.git
```

```
plugin_manager install_bundle  target=<克隆下来的 dsh-screenshot 目录绝对路径>
```

已经安装过、只是源码更新时，重新加载 bundle 即可：

```
plugin_manager set_plugin  target="include:dsh-screenshot"  enabled=true
```

Host 入口修改后需要这一步重新加载；Client 入口 `client.js` 在开发时由 DSH 的 HMR 自动热重载，必要时刷新页面即可看到新按钮。
安装器会把包以链接方式挂进当前 profile 并启用 `include:dsh-screenshot` bundle。无需修改 DSH 本体或 `app.asar`。

## 实现结构

| 半边 | 文件 | 职责 |
|---|---|---|
| Host | `index.js` | 通过 `webServer` 注册 `POST /dsh-screenshot/snip`（`application/json`，请求体上限 8 KB）；按 `hide` 派生 PowerShell helper；校验返回并回传 `{ ok, dataUrl, width, height, bytes }`；管理临时文件、超时与恢复 |
| Client | `client.js` | 在 `conversation.input.right` 注入 24px 描边张开小剪刀按钮；点击打开 portal 菜单；记住上次模式；请求 Host；把 PNG 解码成 `File` 后通过 `DataTransfer` + `drop` 事件交给输入框附件面板 |
| 原生 | `scripts/snip.ps1` + `scripts/DshShot.cs` | 按标题查找目标窗口、按需隐藏并写入句柄记录；抓取整块虚拟屏幕并冻结；无边框置顶 WinForms 遮罩负责拖选、实时尺寸、工具栏、标注和合成；确认后写 PNG 并在 `finally` 中恢复窗口 |
| 兜底 | `scripts/restore.ps1` | helper 超时或异常退出时，Host 用它按记录的窗口句柄把窗口重新显示出来 |
| 自测 | `scripts/selftest-annotations.ps1` | 无头的标注阶段自测，直接加载 `DshShot.cs`，用真实窗口消息驱动选取和标注 |

几个值得说明的取舍：

- **自己画遮罩，不用系统截图工具。** 不依赖 Windows 的 `ms-screenclip:` / AppX 注册，也不受其激活限制；工具栏、文字和微信式的即时编辑体验也完全由插件掌控。
- **用 `drop` 事件而不是 composer 私有 API。** 输入框的附件面板在 `document` 上装了文档级 drop 目标；派发一个带 `DataTransfer` 的合成 `DragEvent`，就会走和真实拖拽相同的上传、预览流程，不依赖包内私有注入。
- **按标题定位窗口。** 客户端把 `document.title` 传给 Host；helper 查找标题包含它的顶层窗口并跳过控制台进程，匹配不到才退回前台窗口；隐藏后还会用 `IsWindowVisible` 复核，藏错窗口时报错而不是给你一张自己聊天的截图。恢复时只恢复自己记录下来的那个句柄。
- **标注在原生层合成。** 标注坐标活在遮罩的选区坐标里，确认时统一画到裁剪图上再写 PNG；浏览器只拿到已经烘焙好标注的成品像素，不用再传回一层 canvas，标注也不会和图片错位。
- **整条链路走 DSH 自己的 Web 服务。** 路由通过 `webServer` 注册，自动沿用 DSH 的连接层认证和同源保护；不再依赖旧版内部 `connection.requestRejection`。

## 开发与验证

没有构建步骤，也没有 npm 依赖。只检查语法：

```powershell
node --check index.js
node --check client.js
```

不碰鼠标跑完整条原生链 —— 隐藏（或加 `-HideWindow 0` 表示不隐藏）、自动框选一个固定区域、保存并恢复：

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass `
  -File scripts\snip.ps1 -OutPath "$env:TEMP\shot.png" `
  -AutoSelect '100,100,800,450' -TitleFragment 'DeepSeek Harness' -TimeoutSeconds 20 -HideWindow 0
```

预期输出一行 `{"ok":true,...,"width":800,"height":450}`；去掉 `-HideWindow 0` 时窗口还会在结束后回到屏幕上。

标注阶段有独立的无头自测：加载真实的 `DshShot.Selector`，用真实窗口消息拖出选区，依次画矩形、椭圆、箭头、多段自由画笔，输入红/蓝/白三色文字（包括用 Enter 提交和点别处提交），再做一次撤销；随后切到移动工具，逐个拖动矩形、椭圆、箭头、画笔笔迹和文字，验证位移正确、点文字时优先命中文字、把椭圆往选区外拖会被夹回边界内，最后用工具栏 ✓ 确认并断言合成结果里五色标注像素都齐全、撤销的笔迹已消失：

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass `
  -File scripts\selftest-annotations.ps1
```

预期结尾是 `SELFTEST OK`。跑的时候遮罩会全屏闪几秒。

注意：跨进程窗口控制类的原生测试要在 DSH 工具沙箱之外运行；插件本身的 helper 由 DSH 的 Host 进程作为普通子进程派生。

## 已知限制

- 仅 Windows；截的是整块虚拟屏幕，多显示器可框选，但不同显示器 DPI 不同时会按同一坐标面拍平。
- 只做基础标注：矩形、椭圆、箭头、画笔、文字、5 种颜色、撤销，以及移动已有标注的位置（暂不支持缩放 / 旋转标注）。**不做 OCR / 文字识别**，也没有马赛克、模糊、滚动长截图、涂鸦回放。
- 画面在进入选区那一刻就冻结了，拖选或标注期间屏幕上的变化不会进入结果。
- 一次只能开一个截图流程；截图进行中按钮禁用，直到确认、取消或超时。
- 确认后的附件依赖当前会话输入框的附件面板；如果界面正在 busy、附件暂停接收，可能不会出现在草稿里。
- 不写入系统剪贴板，没有全局快捷键，也不能「点选某个窗口直接截它」。
- 仅作为 DSH bundle 目录安装，不能当作普通 npm 包单独运行。

## 排障

| 现象 | 含义 |
|---|---|
| 按钮变红，出现红色错误气泡 | Host 侧失败：helper 无法隐藏目标窗口、原生组件编译失败，或返回了非预期结果 |
| 选完后选区里没有新缩略图 | 多半是截图成功但输入框当前不接受附件，或切换了会话/输入框正在忙；稍后重试 |
| 点取消后窗口没有回来 | 不应该发生：helper 在 `finally` 恢复，Host 超时/异常时还会调 `restore.ps1`；若真遇到请保留 DSH 日志排查 |
| 点击菜单没有反应 | 确认 DSH 窗口未被其他全屏独占程序遮挡；`Esc` 或点别处可关闭菜单 |

## 许可证

[MIT](LICENSE)

本项目基于 [arun13144234/dsh-screenshot](https://github.com/arun13144234/dsh-screenshot) 的早期版本继续开发，保留原 MIT 许可证与版权声明。感谢原作者的早期实现。
