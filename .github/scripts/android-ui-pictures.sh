#!/bin/bash
# Usage: android-ui-pictures.sh <debug apk> <release apk>
export PATH="$ANDROID_HOME/platform-tools:$PATH"
APP=io.github.ichpity.phonewebcam
mkdir -p shots
exec > >(tee shots/log.txt) 2>&1

sensor() {
  case $1 in
    up) v=0:9.81:0;; right) v=-9.81:0:0;; down) v=0:-9.81:0;; left) v=9.81:0:0;; flat) v=0:0:9.81;; *) v=$1;;
  esac
  adb emu sensor set acceleration $v > /dev/null; sleep "${2:-3}"
}
dark() { adb shell cmd uimode night $1 > /dev/null; sleep 1; }
font() { adb shell settings put system font_scale $1; sleep 1; }
state() { adb shell am start -S -W -n $APP/.DemoActivity --es state $1 > /dev/null; sleep ${2:-3}; }
shot() { adb exec-out screencap -p > "shots/$1.png"; }
tap() {
  adb shell uiautomator dump /sdcard/ui.xml > /dev/null 2>&1
  local at=$(adb exec-out cat /sdcard/ui.xml | python3 -c "
import sys,re,html
xml=html.unescape(sys.stdin.buffer.read().decode('utf-8')).replace('\u00ad','')
want=sys.argv[1]
for node in re.findall(r'<node [^>]*>', xml):
    t=re.search(r' text=\"(.*?)\" resource',node); t=t.group(1) if t else ''
    d=re.search(r' content-desc=\"(.*?)\" checkable',node); d=d.group(1) if d else ''
    if want in (t,d) or (want.endswith('*') and (t.startswith(want[:-1]) or d.startswith(want[:-1]))):
        x1,y1,x2,y2=map(int,re.search(r'bounds=\"\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]',node).groups())
        print((x1+x2)//2,(y1+y2)//2); break
" "$1")
  [ -z "$at" ] && { echo "NOT FOUND: $1"; shot "missing_$(echo "$1" | tr -dc 'a-zA-Z')"; return 1; }
  adb shell input tap $at; sleep ${2:-2}
}
rotation() { adb shell dumpsys window displays | tr -d '\r' | grep -o -m1 'mCurrentRotation=[A-Z_0-9]*'; }
crashes() { adb logcat -b crash -d | tr -d '\r' | head -60; }
clean_bar() {
  adb shell settings put global sysui_demo_allowed 1
  for command in "enter" "clock -e hhmm 1200" "notifications -e visible false" "battery -e level 100 -e plugged false"; do
    adb shell am broadcast -a com.android.systemui.demo -e command $command > /dev/null
  done
}

pip3 --version > /dev/null; python3 -m venv /tmp/grpc && /tmp/grpc/bin/pip install -q grpcio grpcio-tools protobuf 2>&1 | tail -1
mkdir -p /tmp/emu && /tmp/grpc/bin/python -m grpc_tools.protoc -I "$ANDROID_HOME/emulator/lib" --python_out=/tmp/emu --grpc_python_out=/tmp/emu "$ANDROID_HOME/emulator/lib/emulator_controller.proto"
cat > /tmp/emu/pose.py <<'PY'
import sys, grpc
import emulator_controller_pb2 as pb, emulator_controller_pb2_grpc as service
emulator = service.EmulatorControllerStub(grpc.insecure_channel("localhost:8554"))
angles = [float(a) for a in sys.argv[1:]]
emulator.setPhysicalModel(pb.PhysicalModelValue(target=pb.PhysicalModelValue.ROTATION, value=pb.ParameterValue(data=angles)), timeout=10)
PY
pose() { /tmp/grpc/bin/python /tmp/emu/pose.py $1 $2 $3 2>&1 | tail -2; sleep "${4:-5}"; echo "pose $3: $(rotation)"; }
camera() { adb shell dumpsys media.camera | tr -d '\r' | grep -A2 "Active Camera Clients" | head -3; }
export PC_FOLDER="$PWD/pc" PC_SECONDS=600; mkdir -p "$PC_FOLDER"
both() { shot $1; echo $1 >> "$PC_FOLDER/marks"; sleep 1; }

now() { tail -${1:-1} "$PC_FOLDER/pc.txt"; }
adb shell svc power stayon true; adb shell settings put system accelerometer_rotation 0
adb install "$1" || exit 1
adb shell cmd locale set-app-locales $APP --user 0 --locales de
adb shell pm grant $APP android.permission.CAMERA; adb shell pm grant $APP android.permission.POST_NOTIFICATIONS
clean_bar
adb shell am start -W -n $APP/.MainActivity > /dev/null; sleep 5
tap Weiter 3; tap Einschalten 5
adb forward tcp:47653 tcp:47653
./gradlew :protocol:test --tests '*PcForSession*' --rerun > pc.log 2>&1 &
pc=$!
for i in $(seq 1 90); do grep -q " code " "$PC_FOLDER/pc.txt" 2>/dev/null && break; sleep 1; done
sleep 5; tap Erlauben 6
echo "== nobody listens"; tap "Mikrofon*" 3; shot mic_1_question; tap "Don*" 3; shot mic_2_denied
echo "== the PC asks, the switch is off"; touch "$PC_FOLDER/sound_on"; sleep 4; shot mic_3_wanted; now
tap "Mikrofon*" 3; tap "While using the app" 5; shot mic_4_on; now 2
echo "== notification, Home, lock"; adb shell input keyevent HOME; sleep 4
adb shell cmd statusbar expand-notifications; sleep 3; shot mic_5_notification; adb shell cmd statusbar collapse; now
adb shell input keyevent SLEEP; sleep 6; now; adb shell input keyevent WAKEUP; adb shell wm dismiss-keyguard; sleep 2
adb shell am start -W -n $APP/.MainActivity > /dev/null; sleep 4
echo "== sideways and dark"; pose 0 0 90; shot mic_6_sideways; now; pose 0 0 0; tap "Bildschirm abdunkeln" 5; shot mic_7_dark; now; adb shell input tap 500 700; sleep 2
echo "== the program stops to listen"; rm "$PC_FOLDER/sound_on"; sleep 4; shot mic_8_ready; now 2
touch "$PC_FOLDER/sound_on"; sleep 4; now
echo "== switched off at the phone"; tap "Mikrofon*" 0; for i in 1 2 3; do sleep 1; now; done; shot mic_9_off
echo "== permission taken away and given again"; tap "Mikrofon*" 4; now; adb shell pm revoke $APP android.permission.RECORD_AUDIO; sleep 4
adb shell am start -W -n $APP/.MainActivity > /dev/null; sleep 4; shot mic_a_revoked; tap Einschalten 8; shot mic_b_on_again; now
tap "Mikrofon*" 3; shot mic_c_asked; tap "While using the app" 5; shot mic_d_works; now
echo "== everything off"; tap Ausschalten 3; now 2; adb shell dumpsys media.audio_flinger | tr -d '\r' | grep -ciE "record.*active|active.*record"; adb shell dumpsys audio | tr -d '\r' | grep -A6 -i "recording activity" | tail -7 | cut -c1-180
touch "$PC_FOLDER/stop"; wait $pc; tail -4 pc.log; cp "$PC_FOLDER/pc.txt" shots/
echo "== crashes and freezes"; crashes; adb logcat -d | grep -E "ANR in|Input dispatching timed out" | head
exit 0
