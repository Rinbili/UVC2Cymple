#!/bin/bash
# Run as the active SteamOS user. The optional permissions step is separate.
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"
export XDG_RUNTIME_DIR=/run/user/$(id -u)
export DBUS_SESSION_BUS_ADDRESS=unix:path=$XDG_RUNTIME_DIR/bus
unit=uvc2cymple.service
base="$HOME/UVC2Cymple"
units="$HOME/.config/systemd/user"
file="$units/$unit"
bin="$base/uvc2cymple"
mark='# UVC2Cymple managed'
version=1.1.0-rc1
fail() { echo "ERROR $*" >&2; exit 1; }
ctl() { systemctl --user "$@"; }
owned() { [[ -f $file ]] && grep -Fxq "$mark" "$file"; }
[[ ! -L $base && ! -L $file && ! -L $bin ]] || fail "Unexpected symlink"
if [[ -e $file ]] && ! owned; then fail "Unmanaged service. No changes."; fi
ctl show-environment >/dev/null || fail "User systemd unavailable"
action=$1
id=$2
pc=$3
fmt=$4
auto=$5
[[ $id == auto || $id =~ ^[a-f0-9]{4}:[a-f0-9]{4}$ ]] || fail "Invalid USB ID"
if [[ $pc != auto ]]; then
    [[ $pc =~ ^(10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)[0-9.]+$ ]] || fail "Not a LAN IPv4"
    [[ $pc =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]] || fail "Invalid IPv4"
    for octet in ${pc//./ }; do ((10#$octet < 256)) || fail "Invalid IPv4"; done
fi
[[ $fmt =~ ^(auto|mjpeg|yuyv|uyvy)$ && $auto =~ ^(yes|no)$ ]] || fail "Invalid options"
args=()
if [[ $id != auto ]]; then args+=(--device "$id"); fi
if [[ $fmt != auto ]]; then args+=(--format "$fmt"); fi
case "$action" in
  install)
    if [[ -e $bin ]] && ! owned && [[ ! -e $base/SHA256SUMS ]]; then fail "Unknown existing binary"; fi
    if [[ -e $bin ]] && ! owned; then
        (cd "$base" && sha256sum -c SHA256SUMS) || fail "Old files do not match"
    fi
    chmod 700 sender
    ./sender --self-test
    mkdir -p "$base" "$units"
    files=(uvc2cymple version.txt setup.conf usb-rule.sh)
    before=0; enabled=0
    if owned; then
        cp "$file" prev.service
        if ctl is-active --quiet "$unit"; then before=1; fi
        if ctl is-enabled --quiet "$unit"; then enabled=1; fi
    fi
    for f in "${files[@]}"; do
        [[ ! -L $base/$f && ! -d $base/$f ]] || fail "Unexpected path"
        if [[ -f $base/$f ]]; then cp -p "$base/$f" "prev.$f"; fi
    done
    rollback() {
        set +e
        ctl disable --now "$unit" >/dev/null 2>&1
        for f in "${files[@]}"; do
            if [[ -e prev.$f ]]; then cp -p "prev.$f" "$base/$f"; else rm -f "$base/$f"; fi
        done
        if [[ -f prev.service ]]; then cp prev.service "$file"; else rm -f "$file"; fi
        ctl daemon-reload
        if ((enabled)); then ctl enable "$unit"; fi
        if ((before)); then ctl start "$unit"; fi
        echo "ROLLBACK attempted"
    }
    if [[ $pc != auto ]]; then args+=(--pc "$pc"); fi
    printf '%s\n' "$version" > version
    printf '%s %s %s %s\n' "$id" "$pc" "$fmt" "$auto" > config
    cat > service <<UNIT
$mark
[Unit]
Description=UVC2Cymple mouth sender
StartLimitIntervalSec=0
[Service]
ExecStart=%h/UVC2Cymple/uvc2cymple ${args[*]}
Restart=on-failure
RestartSec=6
TimeoutStopSec=4
NoNewPrivileges=yes
[Install]
WantedBy=default.target
UNIT
    if owned; then ctl stop "$unit"; fi
    trap rollback EXIT
    install -m 755 sender "$bin"
    install -m 700 usb-rule.sh "$base/usb-rule.sh"
    install -m 600 config "$base/setup.conf"
    install -m 600 version "$base/version.txt"
    install -m 644 service "$file"
    cmp -s sender "$bin"
    ctl daemon-reload
    if [[ $auto == yes ]]; then
        ctl enable "$unit"
        ctl is-enabled --quiet "$unit"
    else
        ctl disable "$unit"
    fi
    ctl start "$unit"
    trap - EXIT
    echo "INSTALLED $version"
    ;;
  remove)
    owned || fail "Managed service not found"
    ctl disable --now "$unit"
    rm -f -- "$file"
    ctl daemon-reload
    rm -f -- "$bin" "$base/version.txt" "$base/setup.conf"
    if [[ ! -e /etc/udev/rules.d/71-uvc2cymple.rules ]]; then rm -f -- "$base/usb-rule.sh"; fi
    rmdir "$base" 2>/dev/null || true
    if ctl is-active --quiet "$unit" || [[ -e $file || -e $bin ]]; then fail "Removal incomplete"; fi
    echo REMOVED
    exit 0 ;;
  start|stop)
    owned || fail "Not installed"
    ctl "$action" "$unit" ;;
  probe)
    owned || fail "Not installed"
    if ctl is-active --quiet "$unit"; then
        ctl stop "$unit"
        trap 'ctl start "$unit"' EXIT
    fi
    timeout -k 2 15 "$bin" --probe "${args[@]}"
    if [[ -n $(trap -p EXIT) ]]; then ctl start "$unit"; trap - EXIT; fi ;;
  status) ;;
  *) fail "Invalid operation" ;;
esac
echo "STATE=$(ctl is-active "$unit" || true)"
echo "AUTOSTART=$(ctl is-enabled "$unit" 2>/dev/null || true)"
if [[ -x $bin ]]; then
    timeout 5 "$bin" --list || true
    journalctl --user --no-pager -o cat -u "$unit" -n 8 2>/dev/null || true
fi
