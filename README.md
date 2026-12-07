# GitHub / Gmail 通道工具

Windows 单文件小工具（C# WinForms，基于 .NET Framework 4，免安装、不写注册表自启）。用于改善 GitHub 访问，并提供 Gmail 通道诊断。

> 版本：**v1.2** ｜ 运行环境：Windows 7 / 10 / 11（自带 .NET Framework 4，无需额外运行时）
> 仅用于访问 GitHub 代码与开发者资源、本人邮箱等合规用途。

## 功能

### 1. 直连修复（GitHub）
- 后台测速，为 GitHub 各域名优选可用 IP，写入系统 hosts 并刷新 DNS。
- 写完后自动真实访问 `github.com` 测试；不通就自动换下一个 IP 继续重试，直到打通。
- 「还原 hosts」一键撤销，只清除本工具写入的标记块，不影响原有 hosts 记录。

### 2. 下载加速（GitHub）
- 粘贴仓库页、raw 文件、Release 下载或 clone 地址，自动套上当前存活的公共镜像前缀并复制到剪贴板。
- 实时标注各镜像「可用 / 失效」，转换时优先取存活节点。

### 3. Gmail 通道
- 检测本机直连与已有代理（系统代理 + 常见本地代理端口）能否访问 `mail.google.com`。
- 给出诊断结论（直连可用 / 经代理可用 / 未检测到代理 / 代理不通），可一键打开 Gmail 网页。

## 使用方法

### 直连修复
1. 点「测速并修复直连」，后台自动探测各域名可用 IP。
2. 弹出 UAC 管理员授权时点「是」（写 hosts 必须管理员权限）。
3. 工具逐个 IP 写入 hosts、刷新 DNS 并实测访问：
   - 打通：日志显示「✔ 访问成功」，刷新浏览器即可访问 GitHub。
   - 不通：自动换下一个 IP 继续测；全部不通会提示改用「下载加速」镜像。
4. 需要恢复原样时点「还原 hosts」。

### 下载加速
1. 把 GitHub 链接粘贴到输入框。
2. 点「转换并复制」，自动拼好加速地址并复制；「浏览器打开」直接访问。

### Gmail 通道
1. 点「检测 Gmail 通道」：先测直连，再扫描本机代理端口与系统代理，经代理逐个实测。
2. 根据结论操作：代理可用则点「打开 Gmail」；未检测到代理时，请先开启你自己的可用代理再回来检测。

界面右上角可切换 暗色 / 浅色 主题，选择自动记忆；「关于」查看版本与功能说明。

## 重要说明（GitHub 与 Gmail 的区别）

- **GitHub** 多为 DNS 污染，真实 IP 可以直连，因此改 hosts、优选 IP 通常有效。
- **Gmail / Google** 在网络层被封锁：Google 各段 IP 的 443 端口不可达，改 hosts、换 IP 都无效，必须经过一个你自己的可用代理（VPN / Clash / V2Ray 等）才能访问。
- 本工具**只检测和诊断本机已有通道，不提供任何代理节点**，也不内置外部节点。
- 公开免费代理节点存在流量劫持、登录凭证与邮件内容泄露的风险，请勿在不可信代理上登录邮箱。

## 从源码编译

使用 .NET Framework 4 自带的 C# 编译器（csc.exe）：

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe ^
  /nologo /target:winexe /codepage:65001 ^
  /out:GitHubChannelTool.exe ^
  /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  Program.cs
```

## 文件结构

```
README.md              # 项目说明与使用方法
Program.cs             # 完整源码（C# WinForms）
使用说明.txt           # 中文使用说明
GitHubChannelTool.exe  # Windows 可执行文件（免安装，解压即用）
```

## 版本历史

- **v1.2**：新增「Gmail 通道」检测面板；主题选择记忆；界面紧凑化、文字加大。
- **v1.1**：hosts 写入后真实访问测试，失败自动换 IP 重试；新增「关于」。
- **v1.0**：hosts 优选 IP 直连修复 + 镜像链接加速。

## 免责声明

本工具按「现状」提供，不附带任何明示或默示担保。使用者需自行承担使用后果，并遵守当地法律法规与相关服务条款。
