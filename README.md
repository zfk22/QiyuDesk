# <img src="docs/images/qiyu-bird.png" width="32" height="32" alt=""> 栖屿桌面 · QiyuDesk

把桌面文件和快捷方式放进分类栏，保留原来的文件位置和 Wallpaper Engine 动态壁纸。常用应用固定在底部，找文件时可以直接搜名字、扩展名或拼音首字母。

**[下载 v1.11.0 · Windows x64 便携版](https://github.com/zfk22/QiyuDesk/releases/download/v1.11.0/QiyuDesk-1.11.0-Windows-x64.zip)**　[升级说明](#升级和退出)　[备份与恢复](#备份与恢复)　[v1.9.0 交互演示](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.0/QiyuDesk-1.9.0-demo.mp4)　[全部版本](https://github.com/zfk22/QiyuDesk/releases)　[更新记录](CHANGELOG.md)　[MIT](LICENSE)

![深色分区视图，六个分类栏、搜索框和底部常用栏](docs/images/desktop.png)

上图使用演示背景、虚构文件名和示例图标。实际运行时，栖屿读取本机图标，沿用你的壁纸。

<details>
<summary>查看浅色紧凑布局，给壁纸留出更多空间</summary>

![浅色紧凑视图，分类栏收在屏幕下方](docs/images/compact.png)

</details>

## 对齐分类栏

拖动一个分类栏的下边缘，接近旁边分类栏的底边时会出现一条细线。松手即可对齐。拖动角点时可以同时对齐两个方向。

![在右下角调整宽高时，同时对齐右侧和下方的分类栏](docs/images/resize-guides.png)

按住 `Shift` 可暂时关闭吸附，按 `Esc` 可取消调整。松手后还能用 `Ctrl + Z` 撤销。[查看 10 秒对齐演示](https://github.com/zfk22/QiyuDesk/releases/download/v1.8.0/QiyuDesk-1.8.0-demo.mp4)

## 第一次使用

1. 下载 [Windows x64 便携版](https://github.com/zfk22/QiyuDesk/releases/download/v1.11.0/QiyuDesk-1.11.0-Windows-x64.zip)，完整解压到桌面以外的固定文件夹，用普通用户权限打开 `栖屿桌面.exe`。
2. 看完三步引导，在最后一步选择「先预览」或「开启桌面模式」。预览时 Windows 和栖屿会同时显示同一批文件。在桌面模式下，栖屿暂时隐藏 Windows 原图标。请先退出其他桌面整理软件，Wallpaper Engine 可以继续运行。
3. 右击任务栏右下角的黑底白雀，选「退出栖屿」结束程序并还原图标。选「恢复原桌面」则还原图标，栖屿继续在后台运行。找不到白雀时，先展开隐藏图标。

![预览模式、桌面模式和安全退出三步引导](docs/images/first-run-1.10.0.png)

新用户如果中途退出，下次启动会重新显示引导。已有布局的用户可在设置底部选择「使用引导」重看，当前模式不变。

程序未做数字签名，实测环境为 Windows 10 22H2 x64 与 .NET Framework 4.8。下载后可用 PowerShell 运行 `Get-FileHash .\QiyuDesk-1.11.0-Windows-x64.zip -Algorithm SHA256`，与[校验文件](https://github.com/zfk22/QiyuDesk/releases/download/v1.11.0/SHA256SUMS.txt)中同名文件的摘要比对。

## 备份与恢复

点右上角齿轮或按 `Ctrl + ,`，在偏好设置底部选择「备份与恢复」。想试一套新布局时，先点「立即备份」。想回到原来的样子，选中对应时间的记录，点「恢复」。重新进入面板可点「撤回上次恢复」。重启后也可以从历史中选择「恢复前」的记录。

<img src="docs/images/recovery-1.11.0.png" alt="备份与恢复面板，自动备份状态与三条示例布局" width="560">

- **备份范围**　分类栏、位置、大小、归类规则、常用项和外观偏好。恢复保留当前桌面模式。桌面上的实际文件不包含在备份中，也不会被移动或删除。
- **保留时间**　每天首次正常运行或跨过午夜后自动保存一次。保留最近 7 个自然日的有效自动备份，以及最近 10 份有效的恢复前副本。手动备份、首次保护、升级前的布局和程序留档单独保留。
- **存储位置**　备份在 `%LOCALAPPDATA%\QiyuDesk\backups`。布局可能含文件名和本机路径，请勿公开上传整个配置目录。

### 进不了桌面时

一次未正常退出会收到提醒。连续两次未正常退出后，再次启动会进入安全模式，暂停加载分类栏、图标和桌面接管。也可从「备份与恢复」主动进入，或在解压目录打开 PowerShell，运行以下命令。

```powershell
.\栖屿桌面.exe --safe-mode
```

检查历史布局，必要时先恢复，再点「返回普通模式」。直接退出会保留暂停状态。文件被占用时，请解除占用后点「重新读取」或「刷新列表」。损坏的备份会标为不可用。

<details>
<summary>查看安全模式界面</summary>

<img src="docs/images/safe-mode-1.11.0.png" alt="连续两次未正常退出后的安全模式" width="560">

</details>

## 常用操作

| 想做什么 | 操作 |
| --- | --- |
| 备份或找回布局 | `Ctrl + ,` 打开设置，选择底部的「备份与恢复」 |
| 隐藏或唤出面板 | 在桌面模式下双击空白处 |
| 唤起栖屿 | `Ctrl + Alt + 空格`，快捷键冲突时双击托盘图标 |
| 切换紧凑和分区布局 | `F6` |
| 进入或退出留白模式 | `F8` |
| 搜索 / 刷新图标 | `Ctrl + F` / `F5` |
| 翻页或预览 | 拖动页码或图标间的空隙。短拖松手回弹，长拖换页，按 `Esc` 取消。也可用滚轮或箭头 |
| 归类或撤销 | 把图标拖到目标分区，看到「松手归入」再松手。点提示条或按 `Ctrl + Z` 撤销 |
| 固定常用项 | 拖入底部常用栏，竖线显示插入位置。最多固定 10 个 |
| 调整透明度和材质 | 拖动右上角滑杆调透明度。设置中可选清透、均衡、柔雾，也能单独调节雾化、关闭文字衬底 |
| 选择打开方式或以管理员身份运行 | 右键项目，按文件类型显示可用选项 |
| 移动或缩放分类栏 | 拖动标题移动，拖动边框或角点调整大小。按住 `Shift` 临时关闭吸附，按 `Esc` 取消 |
| 恢复已删除的分类栏 | `Ctrl + Z` 撤销布局更改，或在分类管理中恢复。删除分类栏不会删除文件 |
| 展开分类或返回 | 单击分类标题展开，按 `Esc` 返回。设置中可关闭界面动效 |

## 升级和退出

1. 从托盘选择「退出栖屿」。请先留存旧程序和 `%LOCALAPPDATA%\QiyuDesk` 目录的副本。旧版不会自动归档自己的程序文件。
2. 将新版 `栖屿桌面.exe` 替换到原位置，重新打开。设置中应显示 `1.11.0`。原路径不变时可以沿用登录启动项。只解压到另一处不会覆盖旧版，旧版仍在运行时通常只会唤起原窗口。
3. 正式版沿用 `%LOCALAPPDATA%\QiyuDesk\layout.xml`。独立试用版的 `QiyuDesk-Trial` 保持分开。v1.11.0 起会保留当前程序副本，程序升级和版本回退仍需手动操作。

要移除栖屿，请先关闭登录启动，从托盘退出，确认系统图标已恢复后再删除程序目录。配置可以单独保留。

## 从源码编译

在 64 位 Windows 上打开 PowerShell。从仓库根目录运行以下命令。使用发布附件中的独立源码包时，先解压，在包含 `build.ps1` 的目录直接执行第二行。

```powershell
Set-Location .\src
.\build.ps1
.\Qiyu.exe --preview
```

构建脚本使用系统自带的 .NET Framework C# 编译器和 WPF。请保留 Windows 系统元数据组件（WinMetadata）。模块和测试参数见[编译说明](src/编译说明.txt)。

上面的 `--preview` 使用临时配置，仍可打开桌面文件，关闭后下次使用新的临时目录。需要构建可与现有桌面同时运行、独立保存设置的试用版时，请使用 `.\build.ps1 -Trial`。不加此参数会生成使用正式配置的常规桌面构建。

### 运行测试

编译完成后在 `src` 目录执行下方命令。界面测试会读取本机桌面，建议使用带有示例文件的测试账户。运行目录中的截图和日志可能包含个人文件名，请勿直接上传。

```powershell
$runDir = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
$exe = (Resolve-Path .\Qiyu.exe).Path
$process = Start-Process -FilePath $exe -ArgumentList '--test','--stress' -WorkingDirectory $runDir.FullName -WindowStyle Hidden -PassThru -Wait
$pass = Join-Path $runDir.FullName 'pass.log'
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $pass)) {
    throw "测试未通过，请检查 $($runDir.FullName) 下的日志"
}
Get-Content -LiteralPath $pass -Tail 8
```

`.\verify.ps1` 单独构建隔离测试程序，检查图标恢复和配置保存。只检查文字渲染时可将上面的参数换成 `'--test','--type-only'`。只检查动画压力测试时可使用 `'--test','--motion-only','--stress'`。

使用 `'--test','--drop-only'` 验证拖放、图标路径和滚轮输入。追加 `'--page-long'` 运行 2048 次中断翻页，或追加 `'--no-motion'` 验证关闭动效时的归类行为。

使用 `'--test','--tray-only'` 检查通知区的 13 档图标，覆盖 16 至 64 像素的尺寸、颜色和透明圆角。

使用 `'--test','--recovery-only','--stress'` 检查备份、文件占用、恢复失败和撤回。分别执行 `.\verify.ps1 -Trial`、`.\verify.ps1 -FreshTrial`、`.\verify.ps1 -Recovery` 可以在模拟桌面中检查试用布局隔离、全新用户引导和连续异常退出。

使用 `'--test','--first-run-only'` 检查首次引导、旧配置、键盘操作和重看路径。输出的 `guide-1.png`、`guide-2.png` 和 `guide-3.png` 只包含引导卡片。`verify.ps1` 还会通过 Windows UI 自动化操作隔离副本的按钮，用模拟图标层验证两种模式和退出恢复。

只检查对齐辅助线时，使用 `'--test','--guides-only'`。再追加 `'--guide-long'`，可在展开和紧凑布局下各验证 1024 次吸附与取消。测试使用隔离配置，读取桌面用于构建界面。

`./verify-launch.ps1` 在隔离目录中模拟安装器关闭，验证主程序、图标保护和主动退出。启动受 Windows 作业限制时遵循启动方的策略。诊断记录保存在 `%LOCALAPPDATA%\QiyuDesk\lifetime.log`。脚本升级时请以新生成的 `last-start.txt` 中的 Process 和版本号确认实际进程。

## 近期版本

### [v1.11.0 · 备份与恢复](https://github.com/zfk22/QiyuDesk/releases/tag/v1.11.0)

本次正式发布包含 [v1.10.0 三步引导](https://github.com/zfk22/QiyuDesk/tree/v1.10.0/src)、自动备份、异常退出检测、安全模式和恢复撤回。[更新记录](CHANGELOG.md)保留了三轮试用版本的源码和差异。

[下载源码包](https://github.com/zfk22/QiyuDesk/releases/download/v1.11.0/QiyuDesk-1.11.0-source.zip) · [审查与测试记录](docs/verification-1.11.0.md) · [反馈问题](https://github.com/zfk22/QiyuDesk/issues)

### [v1.9.1 · 栖枝雀图标](https://github.com/zfk22/QiyuDesk/releases/tag/v1.9.1)

在文件资源管理器中，放大图标能看见五枚指印拼成的山丘、枝叶和小雀。缩小后只保留黑底白雀。双击任务栏通知区里的白雀即可唤起栖屿。找不到时，点任务栏右侧的向上箭头查看隐藏的图标。

![白底五指图案、黑底栖枝雀，以及 16 至 40 像素的通知区图标](docs/images/qiyu-icons-1.9.1.png)

### [v1.9.0 · 连续翻页与拖动预览](https://github.com/zfk22/QiyuDesk/releases/tag/v1.9.0)

翻页中途可直接折返，展开分类时图标从原位过渡到列表。拖动归类先看落点，再决定是否松手。撤销会恢复之前的自动分类或手动规则。新的文字衬底在标题和文件名附近改善对比度，可以单独关闭。选择玻璃质感只改变雾化，保留当前透明度。

### [v1.8.1 · 独立启动](https://github.com/zfk22/QiyuDesk/releases/tag/v1.8.1)

从允许独立启动的临时命令环境打开栖屿后，关闭启动器仍能继续使用桌面。原有登录项和托盘退出方式保持不变。

### [v1.8.0 · 分类栏对齐辅助线](https://github.com/zfk22/QiyuDesk/releases/tag/v1.8.0)

- 拖动上边或下边时显示横向对齐线，拖动左右边时显示竖向对齐线。拖动角点时，两条轴可以独立吸附和释放。
- 边缘相距约 5 DIP 时吸附，继续拖到超过 8 DIP 就能脱开。长线表示同边齐平，短刻度表示相邻框的默认留缝。按住 `Shift` 可以自由调整。
- 松开鼠标保存，`Esc` 取消，`Ctrl + Z` 撤销。本次拖动结束、失去鼠标捕获或工作区变化时，移除辅助线。

[更新记录](CHANGELOG.md)列出了归档时间、版本差异和原始程序的 SHA-256。项目早期开发使用本地归档，Git 历史按可核验的源码快照顺序重建。

## 许可证

[MIT License](LICENSE) · Copyright (c) 2026 zfk22
