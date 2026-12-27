#!/usr/bin/env bash
# Hermetic service tests. No actual systemd, USB access, sudo or network.
set -euo pipefail
root=$(cd "$(dirname "$0")" && pwd)
d=$(mktemp -d)
trap 'rm -rf -- "$d"' EXIT
export HOME="$d/home"
mkdir -p "$HOME" "$d/mock"
export PATH="$d/mock:$PATH"
cat > "$d/mock/systemctl" <<'SH'
#!/usr/bin/env bash
set -eu
[[ $1 == --user ]]
case "$2" in
  show-environment|daemon-reload) ;;
  start) if [[ -f $HOME/fail ]]; then rm "$HOME/fail"; exit 1; fi; touch "$HOME/on" ;;
  stop) rm -f "$HOME/on" ;;
  enable) touch "$HOME/enabled" ;;
  disable) rm -f "$HOME/enabled"; if [[ $3 == --now ]]; then rm -f "$HOME/on"; fi ;;
  is-active) if [[ -f $HOME/on ]]; then echo active; else echo inactive;exit 3;fi ;;
  is-enabled) if [[ -f $HOME/enabled ]]; then echo enabled; else echo disabled;exit 1;fi ;;
  *) exit 2 ;;
esac
SH
printf '#!/bin/bash\necho MOCK_LOG\n' > "$d/mock/journalctl"
chmod +x "$d/mock/"*
run() {
    local temp
    temp=$(mktemp -d "$d/upload.XXXXXXXX")
    cp "$root/manage.sh" "$root/usb-rule.sh" "$temp/"
    printf '#!/bin/bash\necho "MOCK $*"\n' > "$temp/sender"
    bash "$temp/manage.sh" "$@"
}
unit="$HOME/.config/systemd/user/uvc2cymple.service"
run install auto auto auto yes
[[ -f $HOME/on && -f $HOME/enabled ]]
grep -q '^WantedBy=default.target' "$unit"
run probe auto auto auto yes
[[ -f $HOME/on ]]
run stop auto auto auto no
[[ ! -f $HOME/on ]]
run start auto auto auto no
touch "$HOME/fail"
if run install 1234:abcd 192.168.1.3 yuyv no; then exit 2; fi
[[ -f $HOME/on && -f $HOME/enabled ]]
grep -q 'auto auto auto yes' "$HOME/UVC2Cymple/setup.conf"
run install 1234:abcd 192.168.1.3 yuyv no
grep -q -- '--device 1234:abcd --format yuyv --pc 192.168.1.3' "$unit"
[[ ! -f $HOME/enabled && -f $HOME/on ]]
if run install auto 8.8.8.8 auto no; then exit 3; fi
run remove auto auto auto no
[[ ! -f $HOME/on && ! -e $unit && ! -e $HOME/UVC2Cymple/uvc2cymple ]]
echo 'other service' > "$unit"
if run remove auto auto auto no; then exit 4; fi
grep -q 'other service' "$unit"
echo 'PASS install, login, probe, stop/start, rollback, update, private IP, remove, unrelated service protection'
