# <img src="docs/images/qiyu-bird.png" width="32" height="32" alt=""> 栖屿桌面 · QiyuDesk

把桌面文件和快捷方式放进分类栏，保留原来的文件位置和 Wallpaper Engine 动态壁纸。常用应用固定在底部，找文件时可以直接搜名字、扩展名或拼音首字母。

**[下载 v1.9.1 · Windows x64 便携版](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.1/QiyuDesk-1.9.1-Windows-x64.zip)**　[v1.9.0 交互演示](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.0/QiyuDesk-1.9.0-demo.mp4)　[全部版本](https://github.com/zfk22/QiyuDesk/releases)　[更新记录](CHANGELOG.md)　[MIT](LICENSE)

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

1. 下载 [`QiyuDesk-1.9.1-Windows-x64.zip`](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.1/QiyuDesk-1.9.1-Windows-x64.zip)，将压缩包完整解压到一个长期保留的文件夹。建议放在桌面以外。
2. 双击 `栖屿桌面.exe`，普通用户权限即可。新配置会先进入预览，可能同时看到两层图标。
3. 点击右上角齿轮，开启「桌面模式」。栖屿会临时隐藏 Windows 原生图标，退出后恢复。请先退出其他桌面整理工具，Wallpaper Engine 可以继续运行。

开发和验证环境为 Windows 10 22H2 x64 与 .NET Framework 4.8。程序未做数字签名。可在下载目录运行 `Get-FileHash .\QiyuDesk-1.9.1-Windows-x64.zip -Algorithm SHA256`，与[校验文件](https://github.com/zfk22/QiyuDesk/releases/download/v1.9.1/SHA256SUMS.txt)中同名文件的摘要比对。

想单独试用时，在解压目录打开 PowerShell，运行 `.\栖屿桌面.exe --preview`。此模式使用临时配置，仍会读取桌面项目以显示预览。

## 常用操作

| 想做什么 | 操作 |
| --- | --- |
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

个人配置保存在 `%LOCALAPPDATA%\QiyuDesk\layout.xml`。升级或试用旧版前，先从托盘选择「退出栖屿」，备份该目录，再把同名程序替换到原来的位置。解压到另一处不会自动覆盖旧版。若移动程序，请在设置中重新开启登录启动。

要移除栖屿，请先关闭登录启动，从托盘退出，确认系统图标已恢复后再删除程序目录。配置可以单独保留。

## 从源码编译

在 64 位 Windows 上打开 PowerShell。从仓库根目录运行以下命令。使用发布附件中的独立源码包时，先解压，在包含 `build.ps1` 的目录直接执行第二行。

```powershell
Set-Location .\src
.\build.ps1
.\Qiyu.exe --preview
```

构建脚本使用系统自带的 .NET Framework C# 编译器和 WPF。请保留 Windows 系统元数据组件（WinMetadata）。模块和测试参数见[编译说明](src/编译说明.txt)。

### 运行测试

编译完成后在 `src` 目录执行下方命令。界面测试会读取本机桌面，建议使用带有示例文件的测试账户。运行目录中的截图和日志可能包含个人文件名，请勿直接上传。

```powershell
$runDir = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
$exe = (Resolve-Path .\Qiyu.exe).Path
$process = Start-Process -FilePath $exe -ArgumentList '--test','--stress' -WorkingDirectory $runDir.FullName -PassThru -Wait
$pass = Join-Path $runDir.FullName 'pass.log'
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $pass)) {
    throw "测试未通过，请检查 $($runDir.FullName) 下的日志"
}
Get-Content -LiteralPath $pass -Tail 8
```

`.\verify.ps1` 单独构建隔离测试程序，检查图标恢复和配置保存。只检查文字渲染时可将上面的参数换成 `'--test','--type-only'`。只检查动画压力测试时可使用 `'--test','--motion-only','--stress'`。

使用 `'--test','--drop-only'` 验证拖放、图标路径和滚轮输入。追加 `'--page-long'` 运行 2048 次中断翻页，或追加 `'--no-motion'` 验证关闭动效时的归类行为。

使用 `'--test','--tray-only'` 检查通知区的 13 档图标，覆盖 16 至 64 像素的尺寸、颜色和透明圆角。

只检查对齐辅助线时，使用 `'--test','--guides-only'`。再追加 `'--guide-long'`，可在展开和紧凑布局下各验证 1024 次吸附与取消。测试使用隔离配置，读取桌面用于构建界面。

`./verify-launch.ps1` 在隔离目录中模拟安装器关闭，验证主程序、图标保护和主动退出。启动受 Windows 作业限制时遵循启动方的策略。诊断记录保存在 `%LOCALAPPDATA%\QiyuDesk\lifetime.log`。脚本升级时请以新生成的 `last-start.txt` 中的 Process 和版本号确认实际进程。

## 近期版本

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
