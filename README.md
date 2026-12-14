# 栖屿桌面 · QiyuDesk

把桌面文件和快捷方式放进分类栏，保留原来的文件位置和 Wallpaper Engine 动态壁纸。常用应用固定在底部，找文件时可以直接搜名字、扩展名或拼音首字母。

**[下载 v1.7.1 · Windows x64 便携版](https://github.com/zfk22/QiyuDesk/releases/download/v1.7.1/QiyuDesk-1.7.1-Windows-x64.zip)**　[11 秒动效演示](https://github.com/zfk22/QiyuDesk/releases/download/v1.7.1/QiyuDesk-1.7.1-demo.mp4)　[全部版本](https://github.com/zfk22/QiyuDesk/releases)　[更新记录](CHANGELOG.md)　[MIT](LICENSE)

![深色分区视图，六个分类栏、搜索框和底部常用栏](docs/images/desktop.png)

上图使用演示背景、虚构文件名和示例图标。实际运行时，栖屿读取本机图标，沿用你的壁纸。

<details>
<summary>查看浅色紧凑布局，给壁纸留出更多空间</summary>

![浅色紧凑视图，分类栏收在屏幕下方](docs/images/compact.png)

</details>

## 第一次使用

1. 下载 [`QiyuDesk-1.7.1-Windows-x64.zip`](https://github.com/zfk22/QiyuDesk/releases/download/v1.7.1/QiyuDesk-1.7.1-Windows-x64.zip)，将压缩包完整解压到一个长期保留的文件夹。建议放在桌面以外。
2. 双击 `栖屿桌面.exe`，普通用户权限即可。新配置会先进入预览，可能同时看到两层图标。
3. 点击右上角齿轮，开启「桌面模式」。栖屿会临时隐藏 Windows 原生图标，退出后恢复。请先退出其他桌面整理工具，Wallpaper Engine 可以继续运行。

开发和验证环境为 Windows 10 22H2 x64 与 .NET Framework 4.8。程序未做数字签名。可在下载目录运行 `Get-FileHash .\QiyuDesk-1.7.1-Windows-x64.zip -Algorithm SHA256`，与[校验文件](https://github.com/zfk22/QiyuDesk/releases/download/v1.7.1/SHA256SUMS.txt)中同名文件的摘要比对。

想单独试用时，在解压目录打开 PowerShell，运行 `.\栖屿桌面.exe --preview`。此模式使用临时配置，仍会读取桌面项目以显示预览。

## 常用操作

| 想做什么 | 操作 |
| --- | --- |
| 隐藏或唤出面板 | 在桌面模式下双击空白处 |
| 唤起栖屿 | `Ctrl + Alt + 空格`，快捷键冲突时双击托盘图标 |
| 切换紧凑和分区布局 | `F6` |
| 进入或退出留白模式 | `F8` |
| 搜索 / 刷新图标 | `Ctrl + F` / `F5` |
| 调整透明度 | 拖动右上角滑杆，在设置中另调背景雾化 |
| 选择打开方式或以管理员身份运行 | 右键项目，按文件类型显示可用选项 |
| 移动或缩放分类栏 | 拖动标题、四边或四角 |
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

## 本版变更

**[v1.7.1 · 浅色文字与混合排版](https://github.com/zfk22/QiyuDesk/releases/tag/v1.7.1)**

- 移除浅色模式下文件名、标题、时钟和工具栏文字的白色重影，保留深色主题的原有绘制方式。
- 中文和西文使用微软雅黑 UI 与 Segoe UI，调整字号、行距、数量标记和玻璃表面的明暗。
- 新增四档渲染比例的文字亮边检测，覆盖主题切换、搜索、紧凑布局和设置预览。

[更新记录](CHANGELOG.md)列出了归档时间、版本差异和原始程序的 SHA-256。项目早期开发使用本地归档，Git 历史按可核验的源码快照顺序重建。

## 许可证

[MIT License](LICENSE) · Copyright (c) 2026 zfk22
