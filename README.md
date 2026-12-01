<h1 align="center">🍉 WaterMelon</h1>

<p align="center">轻量的 Windows 饮水记录与提醒工具</p>

<p align="center">
  <a href="https://github.com/Lsq6647/WaterMelon"><img src="https://img.shields.io/github/stars/Lsq6647/WaterMelon?style=flat-square&amp;label=Stars&amp;color=F4B942" alt="GitHub Stars"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-2563EB?style=flat-square" alt="Windows 10 / 11">
  <img src="https://img.shields.io/badge/数据-本地保存-15996E?style=flat-square" alt="数据本地保存">
</p>

WaterMelon 是一款面向 Windows 10 和 Windows 11 的饮水记录工具。你可以快速记下一杯水，查看每日目标进度，并按自己的作息安排提醒。应用支持离线使用，饮水记录和设置都保存在本机。

## 功能

- **快速记录** · 可用预设水量或自定义常用杯量一键记水，也可指定日期和时间补记。
- **每日目标** · 设置目标水量，查看当天已喝水量、饮水次数和完成百分比。
- **饮水趋势** · 按日、周、月、年查看饮水量和记录次数，支持选择日期回看。
- **循环提醒** · 配置多条提醒，分别选择星期、时段和间隔。提醒在右下角显示，点击「关闭」后收起。
- **三个桌面入口** · 仪表盘适合查看全局，置顶卡片适合随手记录，托盘速记适合窗口收起后继续使用。

## 界面预览

### 桌面仪表盘

<img width="976" alt="WaterMelon 桌面仪表盘，包含今日饮水进度、记录和趋势图" src="https://github.com/user-attachments/assets/19068a61-6613-4da2-bdbc-9e8de28f992a" />

### 悬浮卡片与托盘速记

<table>
  <tr>
    <td align="center" valign="top"><img width="281" alt="WaterMelon 悬浮卡片" src="https://github.com/user-attachments/assets/d9bd7f40-011f-4014-ab27-89d757fbf03b" /></td>
    <td align="center" valign="top"><img width="329" alt="WaterMelon 托盘速记面板" src="https://github.com/user-attachments/assets/9408e50f-f497-4331-a86a-0d7a7220e945" /></td>
  </tr>
</table>

## 安装与使用

1. 从 [GitHub 仓库](https://github.com/Lsq6647/WaterMelon) 下载正式版安装包 **`WaterMelonSetup.exe`**。
2. 双击安装包，为当前 Windows 用户安装。安装无需管理员权限。安装包未进行代码签名，Windows 可能会显示发布者提示。
3. 在开始菜单搜索 **WaterMelon** 并打开。启动时会显示仪表盘和可拖动的置顶卡片。
4. 关闭或最小化窗口后，程序继续在托盘运行。左键点击 🍉 图标打开速记面板，右键可以恢复窗口、进入提醒设置或退出应用。

更新时先从托盘退出应用，再运行新安装包。饮水记录和提醒设置会随本地数据保留。

## 本地数据

| 内容 | 路径 |
| --- | --- |
| 饮水记录、目标、杯量和提醒规则 | `%LOCALAPPDATA%\WaterTracker\data.json` |
| 当前用户的安装目录 | `%LOCALAPPDATA%\Programs\WaterTracker` |

提醒按本机时间和所选星期触发，应用需保持运行。备份数据时，可先退出应用，再复制 `data.json`。

## 从源码构建

项目使用 C#、Windows Forms 和 .NET Framework。将源码下载到 Windows 电脑后，在项目目录打开 PowerShell 并执行：

```powershell
.\Build.ps1
```

构建脚本生成应用程序 `WaterTracker.exe` 和安装程序 `WaterTrackerSetup.exe`。正式发布包使用文件名 `WaterMelonSetup.exe`。

## 反馈与支持

欢迎在 [GitHub Issues](https://github.com/Lsq6647/WaterMelon/issues) 提交问题或改进建议。报告问题时，附上 Windows 版本、操作步骤和截图会更容易定位。

如果 WaterMelon 对你有帮助，欢迎给项目点一颗 ⭐。

## Star 趋势

[![WaterMelon GitHub Star 趋势](https://api.star-history.com/svg?repos=Lsq6647%2FWaterMelon&type=Date)](https://www.star-history.com/#Lsq6647/WaterMelon&Date)
