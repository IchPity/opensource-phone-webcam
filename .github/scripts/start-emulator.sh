#!/bin/bash
# Starts an Android emulator with a camera on each side on a GitHub runner with Ubuntu, and waits until it can be used.
# Usage: start-emulator.sh "system-images;android-34;default;x86_64"
set -euo pipefail
image=$1

export PATH="$ANDROID_HOME/cmdline-tools/latest/bin:$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
# Without this, avdmanager and the emulator look in different folders
export ANDROID_AVD_HOME="$HOME/.android/avd"
mkdir -p "$ANDROID_AVD_HOME"

sudo apt-get install -y -qq libpulse0 > /dev/null
sudo chmod 666 /dev/kvm
sdkmanager --install emulator "$image" < <(yes 2> /dev/null) > sdkmanager.log || { cat sdkmanager.log; exit 1; }
echo no | avdmanager --silent create avd --force --name test --package "$image" --device pixel_6
echo "Installed after $SECONDS s."

emulator -avd test -no-window -no-audio -no-boot-anim -no-snapshot -no-metrics -gpu swiftshader_indirect \
    -camera-back virtualscene -camera-front emulated -memory 4096 > emulator.log 2>&1 &
emulator=$!
until [ "$(adb shell getprop sys.boot_completed 2> /dev/null | tr -d '\r')" = 1 ]; do
    if ! kill -0 $emulator 2> /dev/null || [ $SECONDS -gt 300 ]; then
        echo "The emulator did not start."
        cat emulator.log
        exit 1
    fi
    sleep 1
done
echo "Ready after $SECONDS s."
