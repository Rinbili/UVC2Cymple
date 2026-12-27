# UVC2Cymple · Steam Frame 单目嘴捕

将 USB UVC 摄像头连接到 Steam Frame，由头显上的 SteamOS ARM64 服务把嘴部图像直接发送给 Windows 上的 Cymple。适用于带 USB 主控、支持 UVC 的 GC0308 等摄像头模组。项目只处理外接单目嘴捕，不接管头显眼追。

**[下载 Windows x64 安装助手 · 1.1.0 RC1](https://github.com/Rinbili/UVC2Cymple/releases/download/v1.1.0-rc1/UVC2CympleSetup-1.1.0-rc1.exe)** · [版本说明与校验文件](https://github.com/Rinbili/UVC2Cymple/releases/tag/v1.1.0-rc1) · [稳定版](https://github.com/Rinbili/UVC2Cymple/releases/latest)

## 通过 USB 安装

1. 在头显「Steam 设置 → 系统」启用开发者模式。用后部 USB-C 接口和数据线连接电脑。
2. 在 Windows 打开安装助手，确认目标头显。单相机、单接收端环境下可保留默认设置。点击「安装并启动」。
3. 接入 UVC 相机，确保头显与电脑处于同一可信局域网。在 Cymple 中开启单目嘴捕并查看画面。

安装助手内置 ADB，无需配置 SSH。勾选「登录头显时自动启动」会启用 systemd 用户服务。自动发现模式在收到 PC 心跳后开始采集，心跳超时后释放相机。固定 IP 模式不受心跳控制。

[安装、更新、权限管理和卸载](setup/使用说明.md)

![UVC2Cymple 安装助手](setup/preview.png)

## 通过 SSH 安装（可选）

如需手动部署，请从 [1.1.0 RC1 发布页](https://github.com/Rinbili/UVC2Cymple/releases/tag/v1.1.0-rc1) 下载 `UVC2Cymple-1.1.0-rc1-SteamFrame-arm64.zip`。两种方式使用相同的服务名和程序目录。SSH 菜单会重写服务配置，使用图形安装助手后请通过同一工具维护。

1. 阅读 [Valve 的 Steam Frame 调试说明](https://partner.steamgames.com/doc/steamhardware/steamframe/debugging?l=english)。在头显开启开发者模式并设置用户密码，确认 SSH 可用。电脑和头显接入同一可信局域网。电脑端打开 Cymple 的单目嘴捕，停止其他嘴捕发送器。
2. **完整解压**安装包。在 Windows 双击 `SteamFrame.cmd`，输入头显的 IPv4，选 1 传输并打开菜单。需要 Windows OpenSSH 客户端。首次连接请核实 SSH 主机指纹。传输与登录可能分别要求输入密码，输入时终端不显示字符。脚本只通过 SSH/SCP 操作指定的头显，不保存密码。以后选 2 打开已安装的菜单即可。
3. 在头显菜单选 1 列出相机。插拔前后对比可找到设备的 VID:PID 和 USB 节点。接着选 2 进行 5 秒本地试拍，不发送或保存画面。若出现权限错误，可按下文说明选 7。
4. 试拍有可用帧后选 3 后台启动。只有一台 UVC 设备时 VID:PID 可留空。建议填写运行 Cymple 的 **电脑 IPv4**。留空会自动发现，自动发现只适合可信且仅有一个接收端的网络。
5. 选 4 看日志，选 0 退出菜单。用户服务在本次用户会话内继续运行，不设置开机启动。**选 5 停止发送**。也可以选 6 在前台运行，按 Ctrl+C 退出。若系统没有可用的 systemd 用户会话，请使用选项 6 并保持终端连接。

选 3 会写入用户级 `~/.config/systemd/user/uvc2cymple.service`。USB 断开或启动失败时服务每 5 秒重试。更新前请先选 5。卸载时先停止服务，再删除该服务文件及 `~/UVC2Cymple` 目录并执行 `systemctl --user daemon-reload`。

### 手动传输

如果系统不允许运行 PowerShell 脚本，可在解压后的目录打开终端，以实际头显 IP 替换下面的示例。也可以通过桌面模式复制文件至头显用户主目录下的 UVC2Cymple 文件夹。

```powershell
ssh steamos@192.168.1.20 "mkdir -p UVC2Cymple"
scp uvc2cymple menu.sh SHA256SUMS steamos@192.168.1.20:UVC2Cymple/
ssh -t steamos@192.168.1.20 "cd UVC2Cymple && sha256sum -c SHA256SUMS && bash menu.sh"
```

### 终端模式（头显上执行）

```sh
cd ~/UVC2Cymple
chmod +x uvc2cymple
./uvc2cymple --self-test
./uvc2cymple --list
./uvc2cymple --modes
./uvc2cymple --probe
./uvc2cymple --pc 192.168.1.10 --size 320x240 --fps 30 --format yuyv
```

程序无参数运行时会自动发现并向 PC 发送嘴部图像。多个相机可加 `--device 1234:abcd`，编号相同的相机请只连接一只。`--size`、`--fps`、`--format` 可以分别省略。支持 MJPEG、YUYV、UYVY，优先尝试 320×240、30 FPS。YUV 模式提取亮度并缩放为 240×176 灰度 JPEG。MJPEG 模式保留相机编码，若出现花屏、画面过大或丢帧，优先试 YUYV。仅处理单目嘴部。

### 排查

- **找不到设备**。本程序使用 libusb / libuvc，直接访问 USB，无需内核提供 /dev/video 节点。确认接线、供电、数据线和 UVC 支持。关闭其他占用摄像头的应用。
- **Access denied**。菜单 7 会要求输入列表中的完整节点，例如 `/dev/bus/usb/001/004`。确认是外接相机并输入 yes 后，它使用 sudo setfacl 临时授予当前用户对该 USB 设备的读写权限。拔出后权限失效。该授权覆盖该设备全部接口。如果系统没有 setfacl，请使用系统提供的 USB 设备授权方式。程序本身不需要以 root 运行。
- **USB 有帧但 UDP 为 0**。检查 PC 是否在同一局域网，优先手动指定 PC 私网 IPv4。检查防火墙是否允许 Cymple 在可信局域网接收 UDP 23303。若使用自动发现，检查路由器的客户端隔离和组播限制。
- **UDP 有帧但 PC 无画面**。发送计数仅代表本机发包成功，需在 PC 预览确认。确认单目嘴捕已打开，尝试 YUYV 或较小分辨率。超过 65535 字节的 JPEG 会被跳过。

## 协议与隐私

与 [Project Cymple](https://github.com/Dominocs/Project_Cymple/tree/main/esp%E6%BA%90%E4%BB%A3%E7%A0%81/src) 的 V2 嘴捕报文互通。固定地址模式直接发送。自动模式监听 `239.255.0.100:23302`，选择从 UDP 23303 发出 4 字节全零心跳的第一个私网地址，5 秒未续期后释放相机并等待重新发现。每个 UDP 包为 12 字节小端头加最多 1400 字节 JPEG 分片，类型 5，设备标志 2。**协议无加密和身份验证**。不要在公共网络上使用。正常工作不写入视频文件，不提供 HTTP 服务。

## 重新编译

Python 3.10+ 和 Zig 0.14.1，设置 ZIG 环境变量指定编译器路径或将 zig 加入 PATH。在仓库根目录或发行包内的 source 目录执行如下命令。

```sh
python build.py --test
python build.py
python package.py
```

构建时按 SHA-256 校验依赖。目标为 Linux AArch64 musl 静态可执行文件。ARM64 ZIP 包包含本程序源码、依赖源文件与构建脚本。可在 source/.deps 下解开依赖并修改后重新链接。libusb 1.0.29 使用 LGPL-2.1 或后续版本，libuvc 0.0.9 使用 BSD，stb_image_write 使用 MIT，musl 见 musl-COPYRIGHT。项目独立实现，未获 Valve 或 Cymple 官方认证。
