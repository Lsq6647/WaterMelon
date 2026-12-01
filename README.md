# 🍉WaterMelon

双击 WaterTrackerSetup.exe，即可为当前 Windows 用户安装。
在开始菜单搜索 WaterMelon启动。启动时打开桌面仪表盘，并在桌面右上方显示可拖动的置顶卡片。
关闭或最小化窗口后，左键点击系统托盘水量入口打开速记，右键可以恢复窗口、设置提醒和退出程序。

- 数据文件位于 %LOCALAPPDATA%\WaterTracker\data.json。
- 提醒按本机时间和选定星期触发。后台运行即可提醒，通知显示受 Windows 通知设置影响。
- 安装位置为 %LOCALAPPDATA%\Programs\WaterTracker，无需管理员权限。
- Windows 10/11 上使用系统自带的 .NET Framework 4.x。安装程序未做代码签名。
- 源码构建方式为在 PowerShell 中执行 .\Build.ps1，生成 WaterTracker.exe 和 WaterTrackerSetup.exe。


