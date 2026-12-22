#!/usr/bin/env bash
# MosPractice Companion Installer for Linux (Zero Dependencies)
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
INSTALL_DIR="$HOME/.local/share/mospractice"
BIN_DIR="$HOME/.local/bin"
DESKTOP_DIR="$HOME/.local/share/applications"

mkdir -p "$INSTALL_DIR" "$BIN_DIR" "$DESKTOP_DIR"
cp "$SCRIPT_DIR/MosPractice.Runner" "$INSTALL_DIR/MosPractice.Runner"
if [ -d "$SCRIPT_DIR/Exams" ]; then
  cp -r "$SCRIPT_DIR/Exams" "$INSTALL_DIR/"
fi
chmod +x "$INSTALL_DIR/MosPractice.Runner"
ln -sf "$INSTALL_DIR/MosPractice.Runner" "$BIN_DIR/mospractice-runner"

cat > "$DESKTOP_DIR/mospractice.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=MosPractice Companion
Comment=Luyen thi MOS Excel, Word, PowerPoint (LibreOffice / OOXML)
Exec=$INSTALL_DIR/MosPractice.Runner
Terminal=false
Categories=Education;Office;
EOF

echo "Da cai xong MosPractice Companion cho Linux!"
echo "Mo tu menu ung dung 'MosPractice Companion' hoac chay: mospractice-runner"
