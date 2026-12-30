#!/bin/bash
# Installs an APK on the running emulator, starts the app, and fails if it crashes or shows nothing.
# Usage: start-app.sh <apk> <file for a screenshot>
set -euo pipefail
package=io.github.ichpity.phonewebcam
export PATH="$ANDROID_HOME/platform-tools:$PATH"

adb install -r "$1"
adb logcat -b crash -c
adb shell am start -W -n "$package/.MainActivity" | tee start.log
adb exec-out screencap -p > "$2"
if ! grep -q '^Status: ok' start.log || ! adb shell pidof "$package" > /dev/null; then
    adb logcat -b crash -d
    echo "The app does not run."
    exit 1
fi
adb uninstall "$package" > /dev/null
