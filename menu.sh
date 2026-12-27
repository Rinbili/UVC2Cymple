#!/usr/bin/env bash
set -eu
cd -- "$(dirname -- "$0")"
bin="$PWD/uvc2cymple"
chmod +x "$bin"
if [[ $(uname -m) != aarch64 ]]; then echo "This build requires Linux ARM64."; exit 1; fi
"$bin" --self-test
unit=uvc2cymple.service
dir="$HOME/.config/systemd/user"
while true; do
  printf '\nUVC2Cymple 1.1.0-rc1 · Steam Frame\n1  List USB cameras / 列出相机\n2  Local 5s test / 仅本机试拍\n3  Start in background / 后台启动嘴捕\n4  Status / 查看日志\n5  Stop / 停止发送\n6  Foreground stream / 前台运行 (Ctrl+C)\n7  USB access / 临时授权指定相机\n0  Exit menu / 退出菜单，后台继续运行\n'
  read -rp "> " action || exit 0
  case "$action" in
    0) exit 0 ;;
    1) "$bin" --list || true; continue ;;
    4) systemctl --user --no-pager status "$unit" || true
       journalctl --user --no-pager -u "$unit" -n 12 || true; continue ;;
    5) systemctl --user stop "$unit" || true; continue ;;
    7)
      cameras=$("$bin" --list) || { echo 'No UVC device found.'; continue; }
      printf '%s\n' "$cameras"
      read -rp 'USB node (e.g. /dev/bus/usb/001/004): ' node
      if [[ ! $node =~ ^/dev/bus/usb/[0-9]{3}/[0-9]{3}$ || ! -c $node || -L $node ]] ||
          ! awk -v n="$node" '$2 == n { found=1 } END { exit !found }' <<< "$cameras"; then
        echo 'Select one of the UVC nodes listed above.'; continue
      fi
      if [[ -r $node && -w $node ]]; then echo 'Already accessible.'; continue; fi
      if ! command -v setfacl >/dev/null; then echo 'setfacl unavailable. See README.'; continue; fi
      echo "Grant $(id -un) read/write access to this USB device until unplugged: $node"
      read -rp 'Confirm / 确认临时授权 (yes): ' confirm
      if [[ $confirm == yes ]]; then sudo setfacl -m "u:$(id -u):rw" "$node" || echo 'Permission unchanged.'; fi
      continue ;;
    2|3|6) ;;
    *) continue ;;
  esac
  if systemctl --user is-active --quiet "$unit"; then
    echo 'Stop the existing service first (5). 请先选 5 停止后台服务。'; continue
  fi
  "$bin" --list || continue
  args=()
  read -rp 'USB VID:PID (one camera: Enter / 单相机可留空): ' id
  if [[ -n $id ]]; then
    [[ $id =~ ^[[:xdigit:]]{4}:[[:xdigit:]]{4}$ ]] || { echo 'Example: 1234:abcd'; continue; }
    args+=(--device "$id")
  fi
  if [[ $action == 2 ]]; then "$bin" --probe "${args[@]}" || true; continue; fi
  echo 'Only use auto discovery on trusted LANs. 仅在可信局域网使用自动发现。'
  read -rp 'PC IPv4 (Enter = auto / 留空自动发现): ' ip
  if [[ -n $ip ]]; then
    [[ $ip =~ ^(10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)[0-9.]+$ ]] ||
      { echo 'Use a private IPv4 address.'; continue; }
    args+=(--pc "$ip")
  fi
  if [[ $action == 6 ]]; then exec "$bin" "${args[@]}"; fi
  if [[ $PWD != "$HOME/UVC2Cymple" ]]; then
    echo 'Background mode requires ~/UVC2Cymple. Move this folder there first.'; continue
  fi
  mkdir -p "$dir"
  if [[ -e $dir/$unit ]] && ! grep -qx '# UVC2Cymple managed' "$dir/$unit"; then
    echo 'Existing service file is unmanaged. Leaving it unchanged.'; continue
  fi
  {
    echo '# UVC2Cymple managed'
    echo '[Unit]'
    echo 'Description=UVC2Cymple mouth stream'
    echo '[Service]'
    echo "ExecStart=%h/UVC2Cymple/uvc2cymple ${args[*]}"
    echo 'Restart=on-failure'
    echo 'RestartSec=5'
    echo 'TimeoutStopSec=4'
  } > "$dir/$unit"
  systemctl --user daemon-reload
  systemctl --user start "$unit"
  echo 'Started. Check logs with 4. Stop with 5. No boot auto-start.'
done
