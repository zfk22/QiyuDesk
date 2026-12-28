# 栖屿桌面更新记录

早期版本按本地归档顺序导入 Git，提交时间记录导入时间。从 v1.8.0 起，版本标签指向对应的开发提交，独立源码包保留该标签下 `src/` 的原始文件和编码，另附 MIT 许可证。以下日期均按 UTC+8 记录。

未找到可独立核验的 1.1 源码快照，版本从 1.0.0 接到 1.2.0。相邻标签的差异包含这段时间内保留下来的全部变更。

## [v1.11.0 · 备份与恢复](https://github.com/zfk22/QiyuDesk/releases/tag/v1.11.0)

2026-12-28 · [本版源码](https://github.com/zfk22/QiyuDesk/tree/v1.11.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.11.0/QiyuDesk-1.11.0-Windows-x64.zip) · [与 v1.9.1 比较](https://github.com/zfk22/QiyuDesk/compare/v1.9.1...v1.11.0) · [SHA-256](https://github.com/zfk22/QiyuDesk/releases/download/v1.11.0/SHA256SUMS.txt) · [恢复面板](docs/images/recovery-1.11.0.png) · [安全模式](docs/images/safe-mode-1.11.0.png) · [审查与测试记录](docs/verification-1.11.0.md)

- 第一次使用先介绍预览、桌面模式和安全退出。已有布局直接沿用，设置底部可重看引导。
- 在偏好设置底部集中管理每日备份、手动备份、恢复和撤回。保留最近 7 个自然日的有效自动备份与最近 10 份有效的恢复前记录。布局保存在本地，桌面文件保持原位。
- 连续两次未正常退出后，下次启动进入安全模式。按需从设置进入，或使用 `--safe-mode` 启动。引导期间也能请求安全模式，返回普通模式后继续完成首次选择。
- 修复空配置或只有未知字段时可能覆盖有效备用布局的问题。最新历史记录被占用时暂停恢复，解除占用后重新读取。完整性校验失败的记录不能用于恢复。
- 自动备份遇到占用时推迟重试，重试后刷新打开的面板。目标布局已被独占或只读时，在创建撤回记录之前停止恢复。
- 启动检查、旧版布局保护、三步引导与恢复流程增加隔离测试。`--preview` 临时演示使用独立目录，隐藏无法使用的备份和开机启动选项。
- 正式版会沿用 `%LOCALAPPDATA%\QiyuDesk`。试用版配置保持独立。本版未做数字签名，更新及程序版本回退仍需手动进行。

便携包内 `栖屿桌面.exe` 的 SHA-256 为 `c57bff7b36b37d42911da32c5bc0cb2fa9fb4d84127156a71797361a04f1e962`。

以下四轮按原始源码包分别归档。v1.11.0 是包含这些改动的首个公开正式包。

## v1.11.0 Beta 3 · 收起桌面备份入口（本地独立试用）

2026-12-28 · [源码快照](https://github.com/zfk22/QiyuDesk/tree/v1.11.0-beta.3/src) · [与上一轮比较](https://github.com/zfk22/QiyuDesk/compare/v1.11.0-beta.2...v1.11.0-beta.3)

- 「备份与恢复」统一放在偏好设置底部，移除试用版顶栏的按钮、分隔线和旧入口提示。常规构建的托盘通过「设置」进入。
- 点「返回设置」或按 `Esc` 回到原来的滚动位置。连续异常退出和手动安全启动仍可直接打开恢复面板。
- 文件版本为 `1.11.0.2`，沿用之前的试用配置与备份。

## v1.11.0 Beta 2 · 精简备份与恢复面板（本地独立试用）

2026-12-28 · [源码快照](https://github.com/zfk22/QiyuDesk/tree/v1.11.0-beta.2/src) · [与上一轮比较](https://github.com/zfk22/QiyuDesk/compare/v1.11.0-beta.1...v1.11.0-beta.2)

- 移除面板标题旁的试用标签、标题下的说明和自动备份卡片的固定说明。正常状态只显示一行，保留历史布局明细、异常原因和操作反馈。
- 试用版文件版本为 `1.11.0.1`，沿用上一轮试用配置和备份记录。

## v1.11.0 Beta · 备份与恢复（本地独立试用）

2026-12-28 · [源码快照](https://github.com/zfk22/QiyuDesk/tree/v1.11.0-beta.1/src) · [与上一轮比较](https://github.com/zfk22/QiyuDesk/compare/v1.10.0...v1.11.0-beta.1)

- 独立试用包使用单独的窗口、实例和配置目录。首次可读取已有布局的副本，保留三步引导，不接管 Windows 桌面，不写入正式版配置或登录启动项。
- 备份自动覆盖最近 7 个自然日，支持手动保存和版本变更前的布局留档。布局先写入同目录临时文件，验证通过后才用于恢复，最近 10 份恢复前的布局可从历史中找回。
- 检测连续两次未正常退出后暂停加载桌面，支持从面板或使用 `--safe-mode` 主动进入安全模式。安全模式中恢复后等待明确选择，再启动图标加载和桌面服务。
- 主配置和备用配置都损坏时会从历史中寻找可校验的副本。文件占用时仅允许重新读取。无可用副本时保留原文件，可主动重建。
- 增加深浅色恢复面板、程序内压力检查和使用模拟桌面的跨进程测试。本轮当时仅提供本地试用包。

## v1.10.0 · 首次使用引导（本地试用版）

2026-12-28 · [源码快照](https://github.com/zfk22/QiyuDesk/tree/v1.10.0/src) · [与 v1.9.1 比较](https://github.com/zfk22/QiyuDesk/compare/v1.9.1...v1.10.0) · [三步实机图](docs/images/first-run-1.10.0.png)

- 新用户先看到预览模式、桌面模式和安全退出三步说明。示例使用同名文件夹对照两层图标。进入预览前不显示分类栏，只有明确选择桌面模式才会隐藏原图标。
- 首次引导前两步不提供跳过按钮，按 `Esc` 返回上一步。打开托盘设置不会跳过引导，中途退出程序后再次打开仍能看到引导。系统桌面未就绪或 iTop 仍在运行时，可以留在最后一步重试，也可以先预览。
- 已有配置及旧版备份不会触发首次引导。从「偏好设置」底部的「使用引导」可以重看，不改变模式、布局和自启。
- 引导适配深浅主题、小屏、键盘和关闭动效的偏好。增加引导专项检查及隔离桌面上的跨进程验证。

## [v1.9.1 · 栖枝雀图标](https://github.com/zfk22/QiyuDesk/releases/tag/v1.9.1)

2026-12-24 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.9.1/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.1/QiyuDesk-1.9.1-Windows-x64.zip) · [与 v1.9.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.9.0...v1.9.1) · [SHA-256](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.1/SHA256SUMS.txt) · [图标对照](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.1/QiyuDesk-1.9.1-icons.png)

- 文件资源管理器中的程序图标按尺寸切换。40 像素及以下显示纯黑底白雀，44 像素起显示白底五枚墨印，枝条与山丘横贯其间。
- 通知区使用独立的黑底特写。系统更改显示设置后，栖屿重新检查托盘尺寸，保持原来的双击和右键菜单。两套图标都随程序打包。
- 新增 13 档通知区图标检查，覆盖尺寸、颜色和圆角透明度。启动验证记录实际加载的图标宽度。

## [v1.9.0 · 连续翻页、拖动预览与文字衬底](https://github.com/zfk22/QiyuDesk/releases/tag/v1.9.0)

2026-12-24 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.9.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.0/QiyuDesk-1.9.0-Windows-x64.zip) · [与 v1.8.1 比较](https://github.com/zfk22/QiyuDesk/compare/v1.8.1...v1.9.0) · [SHA-256](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.0/SHA256SUMS.txt) · [20 秒交互演示](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.0/QiyuDesk-1.9.0-demo.mp4)

[翻页](https://github.com/zfk22/QiyuDesk/blob/v1.9.0/src/PageGesture.cs) · [归类预览](https://github.com/zfk22/QiyuDesk/blob/v1.9.0/src/DropFeedback.cs) · [材质](https://github.com/zfk22/QiyuDesk/blob/v1.9.0/src/Reading.cs)

- 拖动页码或文件间的空隙预览相邻页，短拖回弹，按 Esc 取消。滚轮可中途反向，翻页只移动文件区。支持 Windows 横向滚轮及小步长输入。
- 从原图标的尺寸和位置开始展开。换行时避开相邻图标，路径冲突时使用局部淡入淡出。双击空白处隐藏和唤出、常用栏连点都能从当前状态接续。
- 拖进分类栏先显示实际落点，松手才更新归类。拖出、切换应用、按 Esc 或接收栏失效都不会提交。点提示条或按 Ctrl + Z 恢复之前的自动或手动规则，磁盘文件原位保留。
- 常用栏显示插入线和满额提示。拖动预览复用同一个图层，不改变接收范围。
- 增加清透、均衡、柔雾三档雾化与独立的文字衬底开关。沿用已保存的透明度、雾化值和主题。衬底不读取壁纸，完全透明时消失。
- 增加中途反向、循环翻页、图标路径、拖放取消、撤销、材质与关闭动画时的回归测试。

## [v1.8.1 · 启动器退出后保持桌面可用](https://github.com/zfk22/QiyuDesk/releases/tag/v1.8.1)

2026-12-24 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.8.1/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.8.1/QiyuDesk-1.8.1-Windows-x64.zip) · [与 v1.8.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.8.0...v1.8.1) · [SHA-256](https://github.com/zfk22/QiyuDesk/releases/download/v1.8.1/SHA256SUMS.txt)

[启动逻辑](https://github.com/zfk22/QiyuDesk/blob/v1.8.1/src/DesktopLaunch.cs) · [专项验证](https://github.com/zfk22/QiyuDesk/blob/v1.8.1/src/verify-launch.ps1)

- 修复从某些安装脚本或开发工具启动后，启动器更新时主程序和图标保护一起结束的问题。仅在 Windows 作业明确允许独立子进程且只配置了随启动器关闭的限制时，交由同一个程序独立运行。保留受限环境的策略。
- 保持登录启动、单实例、主动退出和图标恢复行为。退出后不会自动重开。使用本地的有限大小日志记录启动方式、进程号与正常退出原因，不记录桌面项目。
- 增加隔离测试，模拟启动器结束和不允许独立启动两种情形。

## [v1.8.0 · 分类栏对齐辅助线](https://github.com/zfk22/QiyuDesk/releases/tag/v1.8.0)

2026-12-23 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.8.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.8.0/QiyuDesk-1.8.0-Windows-x64.zip) · [与 v1.7.1 比较](https://github.com/zfk22/QiyuDesk/compare/v1.7.1...v1.8.0) · [SHA-256](https://github.com/zfk22/QiyuDesk/releases/download/v1.8.0/SHA256SUMS.txt) · [10 秒对齐演示](https://github.com/zfk22/QiyuDesk/releases/download/v1.8.0/QiyuDesk-1.8.0-demo.mp4)

[对齐逻辑](https://github.com/zfk22/QiyuDesk/blob/v1.8.0/src/ResizeGuides.cs) · [专项验证](https://github.com/zfk22/QiyuDesk/blob/v1.8.0/src/ResizeGuideChecks.cs)

- 拖动上边或下边时显示横向对齐线，拖动左右边时显示竖向对齐线。拖动角点时，两条轴可以独立吸附和释放。
- 边缘相距约 5 DIP 时吸附，继续拖到超过 8 DIP 就能脱开。长线表示同边齐平，短刻度表示相邻框的默认留缝。按住 `Shift` 可以自由调整。
- 松开鼠标保存，`Esc` 取消，`Ctrl + Z` 撤销。本次拖动结束、失去鼠标捕获或工作区变化时，移除辅助线。

## [v1.7.1 · 浅色文字与混合排版](https://github.com/zfk22/QiyuDesk/releases/tag/v1.7.1)

2026-12-14 11:32:33 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.7.1/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.7.1/QiyuDesk-1.7.1-Windows-x64.zip) · [与 v1.7.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.7.0...v1.7.1)

- 移除浅色模式下文件名、标题、时钟和工具栏文字的白色重影，保留深色主题的原有绘制方式。
- 中文和西文使用微软雅黑 UI 与 Segoe UI，调整字号、行距、数量标记和玻璃表面的明暗。
- 新增四档渲染比例的文字亮边检测，覆盖主题切换、搜索、紧凑布局和设置预览。

## [v1.7.0 · 可中断的展开动画](https://github.com/zfk22/QiyuDesk/releases/tag/v1.7.0)

2026-12-14 11:02:44 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.7.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.7.0/QiyuDesk-1.7.0-Windows-x64.zip) · [与 v1.6.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.6.0...v1.7.0)

- 标题、文件图标和圆角面板从原位置展开，返回时收回。动画进行中也可反向操作。
- 翻页、切换布局、搜索、常用栏排序及双击隐藏等操作加入过渡。设置中可关闭动效。
- 切换结束后移除逐帧监听。检测到动画异常时直接恢复可操作的界面。

## [v1.6.0 · 分类栏自由布局](https://github.com/zfk22/QiyuDesk/releases/tag/v1.6.0)

2026-12-14 10:10:48 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.6.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.6.0/QiyuDesk-1.6.0-Windows-x64.zip) · [与 v1.5.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.5.0...v1.6.0)

- 拖动标题移动分类栏，拖动四边或四角改变尺寸。支持吸附、交换和图标重新排版。
- 删除分类栏只改变视图，文件仍可搜索。通过撤销或分类管理页恢复。
- 分区和紧凑两种布局独立保存位置与尺寸，并适配不同的工作区大小。

## [v1.5.0 · 右键打开方式与全局透明度](https://github.com/zfk22/QiyuDesk/releases/tag/v1.5.0)

2026-12-14 09:25:20 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.5.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.5.0/QiyuDesk-1.5.0-Windows-x64.zip) · [与 v1.4.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.4.0...v1.5.0)

- 按项目类型显示“打开方式…”和“以管理员身份运行”，交由 Windows 处理选择和授权。
- 让时钟、搜索、工具栏、分区、常用栏和状态栏使用相同的透明度设置。滑杆轨道保留底色。
- 新建配置的雾化默认值从 92% 调低到 30%。这一版起保留了可跨电脑试用的便携包。

## [v1.4.0 · 窗口层级、点击反馈与毛玻璃](https://github.com/zfk22/QiyuDesk/releases/tag/v1.4.0)

2026-12-14 03:26:20 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.4.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.4.0/QiyuDesk-1.4.0-Windows-x64.zip) · [与 v1.3.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.3.0...v1.4.0)

- 打开程序时栖屿回到桌面层，避免覆盖应用窗口和稍后出现的登录框。
- 为分区、常用栏及其文件夹入口加入按压、回弹、启动提示和重复点击保护。
- 用 Windows 合成接口沿圆角面板显示雾化，设置中可独立调节强度。接口不可用时回退到半透明渐变。

## [v1.3.0 · 双击空白处隐藏与唤出](https://github.com/zfk22/QiyuDesk/releases/tag/v1.3.0)

2026-12-14 02:58:20 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.3.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.3.0/QiyuDesk-1.3.0-Windows-x64.zip) · [与 v1.2.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.2.0...v1.3.0)

- 在桌面模式下双击壁纸、分区之间的空隙或图标间的空白处，隐藏或恢复整个面板。
- 沿用系统双击速度，区分单击、拖动和控件点击。再次显示时保留原布局与页码。

## [v1.2.0 · 独立入口与透明度滑杆](https://github.com/zfk22/QiyuDesk/releases/tag/v1.2.0)

2026-12-14 02:46:29 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.2.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.2.0/QiyuDesk-1.2.0-Windows-x64.zip) · [与 v1.0.0 比较](https://github.com/zfk22/QiyuDesk/compare/v1.0.0...v1.2.0)

- 桌面存在 Codex 快捷方式时显示单独入口，可在设置中隐藏。
- 顶栏和设置页提供可拖动的透明度滑杆，分区增加细颗粒、渐变和圆角描边。
- 改为后台读取图标，合并文件变化事件，并在配置损坏或资源管理器重启后尝试恢复。

## [v1.0.0 · 桌面分区与壁纸共存](https://github.com/zfk22/QiyuDesk/releases/tag/v1.0.0)

2026-12-13 20:27:54 · [查看源码](https://github.com/zfk22/QiyuDesk/tree/v1.0.0/src) · [下载便携包](https://github.com/zfk22/QiyuDesk/releases/download/v1.0.0/QiyuDesk-1.0.0-Windows-x64.zip)

- 按文件夹、文档、开发、日常应用、游戏和创作工具自动分区，支持手动归类和新建分区。
- 加入紧凑与网格布局、常用栏、拼音首字母搜索和托盘入口。
- 桌面模式临时隐藏 Windows 图标层，保留当前壁纸。退出时由守护进程恢复原生图标。

## 归档程序校验

下表列出解压后 `栖屿桌面.exe` 的 SHA-256。每份发布附件中的 `SHA256SUMS.txt` 另列出下载文件的摘要。重新编译时，编译器写入的时间等信息可能使生成文件的摘要不同。

| 版本 | 原始程序 SHA-256 |
| --- | --- |
| [v1.9.1](https://github.com/zfk22/QiyuDesk/releases/tag/v1.9.1) | `9ba94dda74c7b9e7e523ed05f38c3be3ea6ee2bbfde01fd31565a5c6d8f47c0d` |
| [v1.9.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.9.0) | `62bba2ed9fa7a434859b7ebcc6200a88d0714be9e90227a12a7e95a59daf7848` |
| [v1.8.1](https://github.com/zfk22/QiyuDesk/releases/tag/v1.8.1) | `8812ab2685c45dd6be85545a368c3f77a0a988c58f8fda8d631025f996aaf4fb` |
| [v1.8.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.8.0) | `c8d3d131f023b6b1b15c1118fcf599ceae856ab3ab09dd109b495cc1b5b9b7a6` |
| [v1.7.1](https://github.com/zfk22/QiyuDesk/releases/tag/v1.7.1) | `90521de900fb0b693102843bb86797ac4dc26022e5bea5be856d1d4a6c75ee8a` |
| [v1.7.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.7.0) | `f394d22d48903ffa063053295884719558ce2d84ac113ac53afa54e59a36c375` |
| [v1.6.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.6.0) | `3224f1fefb431bfb3c38d06b64d849de7bd7dd88f50b55f5b3b04285edab5485` |
| [v1.5.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.5.0) | `16c66cbcf5a0d56315fb2d23b2a310e5f23236a8f57fc69aa24c55719958a16c` |
| [v1.4.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.4.0) | `c3cd5384da487c129622cc143f4ef18bcd82e96a10cd9fc0591798bf6725891e` |
| [v1.3.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.3.0) | `44f5213b4982253914db14a87b5a21e6d07c93f7b84e26c2e28e30a3b6a80f5f` |
| [v1.2.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.2.0) | `805155e960f40e091681e445dab0f67b00dfe0cd94f873e823c84b99fa395e9b` |
| [v1.0.0](https://github.com/zfk22/QiyuDesk/releases/tag/v1.0.0) | `90a442e639d702e24a53362da11bc0794003c1ce12bdfb9eb9057b12ee6ae46e` |
