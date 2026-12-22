#!/bin/bash
# MosPractice Companion Installer for macOS (Apple Silicon & Intel — Zero Dependencies)
set -e
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
APP_DIR="$HOME/Applications/MosPractice"
mkdir -p "$APP_DIR"
cp -R "$SCRIPT_DIR/MosPractice.Runner" "$APP_DIR/"
if [ -d "$SCRIPT_DIR/Exams" ]; then
  cp -R "$SCRIPT_DIR/Exams" "$APP_DIR/"
fi
chmod +x "$APP_DIR/MosPractice.Runner"
# Remove macOS Gatekeeper quarantine flag on the extracted self-contained binary
xattr -dr com.apple.quarantine "$APP_DIR" 2>/dev/null || true

cat > "$HOME/Desktop/MosPractice.command" <<'EOF'
#!/bin/bash
"$HOME/Applications/MosPractice/MosPractice.Runner"
EOF
chmod +x "$HOME/Desktop/MosPractice.command"

echo ""
echo "======================================================"
echo "  Da cai xong MosPractice Companion cho macOS!"
echo "  Bam dup 'MosPractice.command' tren Desktop de bat dau."
echo "======================================================"
"$APP_DIR/MosPractice.Runner"
