"""Generates the test vectors in this folder. Standard library only: python generate.py

The vectors follow PROTOCOL.md and FRAME-PIPE.md and are written independently of the apps,
so that the Kotlin, C# and C++ code can be checked against them.
"""

import base64
import hashlib
import hmac
import json
import math
import struct
from pathlib import Path
from urllib.parse import quote

HERE = Path(__file__).parent


def b64(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode()


def sha(*parts: bytes) -> bytes:
    return hashlib.sha256(b"".join(parts)).digest()


def mac(key: bytes, *parts: bytes) -> bytes:
    return hmac.new(key, b"".join(parts), hashlib.sha256).digest()


def write(name: str, data) -> None:
    text = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
    (HERE / name).write_text(text, encoding="utf-8", newline="\n")


# --- pairing ---------------------------------------------------------------------------------

def pairing() -> dict:
    cases = []
    for i in range(4):
        f_pc, f_ph = sha(b"pc certificate %d" % i), sha(b"phone certificate %d" % i)
        n_pc, n_ph = sha(b"pc nonce %d" % i), sha(b"phone nonce %d" % i)
        secret = sha(b"secret %d" % i)
        name = ["OFFICE-PC", "Büro PC & Co", "电脑", "a/b?c=d#e%"][i]
        code = int.from_bytes(sha(b"pw1 code", f_pc, f_ph, n_pc, n_ph)[:4], "big") % 1_000_000
        cases.append({
            "pcFingerprint": f_pc.hex(),
            "phoneFingerprint": f_ph.hex(),
            "pcNonce": b64(n_pc),
            "phoneNonce": b64(n_ph),
            "commitment": b64(sha(b"pw1 commit", f_pc, f_ph, n_pc)),
            "code": f"{code:06d}",
            "secret": b64(secret),
            "pairingTag": sha(b"pw1 tag", secret).hex()[:16],
            "pcProof": b64(mac(secret, b"pw1 pc", f_pc, f_ph)),
            "phoneProof": b64(mac(secret, b"pw1 phone", f_ph, f_pc)),
            "pcName": name,
            "qrText": f"phonewebcam://pair?v=1&n={quote(name, safe='')}&f={b64(f_pc)}&s={b64(secret)}",
            "discoveryId": f_ph.hex()[:16],
        })
    good = cases[0]["qrText"]
    return {
        "cases": cases,
        "invalidQrTexts": [
            "",
            "https://example.com/",
            good.replace("v=1", "v=2"),
            good.replace("phonewebcam:", "http:"),
            good.split("&s=")[0],
            good[:-1],
            good + "AA",
            good.replace("&f=", "&f=!"),
        ],
    }


# --- framing ---------------------------------------------------------------------------------

def message(kind: int, flags: int, payload: bytes) -> bytes:
    return struct.pack(">BBHI", kind, flags, 0, len(payload)) + payload


def framing() -> dict:
    ping = json.dumps({"type": "ping", "id": 7, "time": 81234567}, separators=(",", ":")).encode()
    name = json.dumps({"type": "bye", "reason": "user", "note": "Grüße 👋"},
                      separators=(",", ":"), ensure_ascii=False).encode()
    access_unit = bytes.fromhex("000000016742c01f0000000168ce3c800000000165888040")
    delta = bytes.fromhex("00000001419a2404")

    def video(sequence, time, width, height, data):
        return struct.pack(">IQHH", sequence, time, width, height) + data

    def audio(position, time, samples):
        return struct.pack(">QQ", position, time) + struct.pack(f"<{len(samples)}h", *samples)

    return {
        "control": [
            {"hex": message(1, 0, ping).hex(), "json": ping.decode()},
            {"hex": message(1, 0, name).hex(), "json": name.decode()},
        ],
        "video": [
            {"hex": message(2, 1, video(0, 81234567, 1280, 720, access_unit)).hex(),
             "keyFrame": True, "sequence": 0, "captureTime": 81234567,
             "width": 1280, "height": 720, "data": access_unit.hex()},
            {"hex": message(2, 0, video(4294967295, 2 ** 52 + 1, 1920, 1080, delta)).hex(),
             "keyFrame": False, "sequence": 4294967295, "captureTime": 2 ** 52 + 1,
             "width": 1920, "height": 1080, "data": delta.hex()},
        ],
        "audio": [
            {"hex": message(3, 0, audio(position, time, samples)).hex(),
             "position": position, "captureTime": time, "samples": samples}
            for position, time, samples in [
                (0, 81234567, [0, 1, -1, 258, 32767, -32768]),
                (2 ** 40 + 1, 2 ** 52 + 1, [-2]),
            ]
        ],
        "invalidAudio": [
            {"why": "payload over 9616 bytes", "hex": struct.pack(">BBHI", 3, 0, 0, 9617).hex()},
            {"why": "payload shorter than its header", "hex": message(3, 0, b"\0" * 15).hex()},
            {"why": "no samples", "hex": message(3, 0, audio(0, 0, [])).hex()},
            {"why": "half a sample", "hex": message(3, 0, audio(0, 0, [1]) + b"\0").hex()},
        ],
        "ignored": [
            {"why": "unknown flag bits and reserved field on a control message",
             "hex": (struct.pack(">BBHI", 1, 0xF0, 0xBEEF, len(ping)) + ping).hex()},
            {"why": "unknown message type is skipped in a session",
             "hex": message(9, 0, b"future").hex()},
        ],
        "invalid": [
            {"why": "control payload over 65536 bytes", "hex": struct.pack(">BBHI", 1, 0, 0, 65537).hex()},
            {"why": "video payload over 4 MiB", "hex": struct.pack(">BBHI", 2, 0, 0, 4 * 1024 * 1024 + 1).hex()},
            {"why": "length with the highest bit set", "hex": struct.pack(">BBHI", 2, 0, 0, 0xFFFFFFFF).hex()},
            {"why": "video payload shorter than its header", "hex": message(2, 1, b"\0" * 15).hex()},
            {"why": "control payload is not JSON", "hex": message(1, 0, b"{").hex()},
            {"why": "control payload is not an object", "hex": message(1, 0, b"[]").hex()},
            {"why": "type is missing", "hex": message(1, 0, b"{}").hex()},
            {"why": "type is not a string", "hex": message(1, 0, b'{"type":1}').hex()},
            {"why": "payload is not UTF-8", "hex": message(1, 0, b'{"type":"\xff"}').hex()},
        ],
    }


# --- geometry --------------------------------------------------------------------------------

G = 9.81


def gravity(angle: float, lean: float = 0.0):
    """Accelerometer values for a phone turned clockwise by angle and leaned back by lean degrees."""
    a, l = math.radians(angle), math.radians(lean)
    return [round(-math.sin(a) * math.cos(l) * G, 4), round(math.cos(a) * math.cos(l) * G, 4),
            round(math.sin(l) * G, 4)]


def measured(x, y, z):
    share = math.hypot(x, y) / math.sqrt(x * x + y * y + z * z)
    return round(math.degrees(math.atan2(-x, y)) % 360, 1) % 360, round(share, 4)


def scale(framing_mode, w, h, out_w, out_h, rotation):
    c, s = abs(math.cos(math.radians(rotation))), abs(math.sin(math.radians(rotation)))
    if framing_mode == "fill":
        return max((out_w * c + out_h * s) / w, (out_w * s + out_h * c) / h)
    return min(out_w / (w * c + h * s), out_h / (w * s + h * c))


def geometry() -> dict:
    angles = []
    for angle in (0, 12.5, 45, 90, 133, 180, 226, 270, 315, 359):
        for lean in (0, 30, 60):
            x, y, z = gravity(angle, lean)
            value, share = measured(x, y, z)
            angles.append({"x": x, "y": y, "z": z, "angle": value, "inPlaneShare": share})

    rotations = []
    for facing, sensor in (("back", 90), ("back", 270), ("front", 270), ("front", 90), ("external", 0)):
        for angle, tilt in ((0, 0), (90, 0), (180, 0), (270, 0), (37.5, 0), (90, -10), (350, 20)):
            sign = -1 if facing == "front" else 1
            rotations.append({"facing": facing, "sensorOrientation": sensor, "angle": angle, "tilt": tilt,
                              "rotation": round((sensor + sign * angle + tilt) % 360, 4)})

    scales = []
    for w, h in ((1920, 1080), (1440, 1080), (2560, 1920), (4000, 3000)):
        for out_w, out_h in ((1280, 720), (1920, 1080)):
            for rotation in (0, 90, 180, 270, 10, 45, 100):
                scales.append({"source": [w, h], "output": [out_w, out_h], "rotation": rotation,
                               "fill": round(scale("fill", w, h, out_w, out_h, rotation), 6),
                               "fit": round(scale("fit", w, h, out_w, out_h, rotation), 6)})

    # Accelerometer samples every 20 ms. "expect" is the position in effect at the end of the step.
    follow = [
        {"name": "turn to landscape and back", "steps": [
            {"angle": 0, "ms": 500, "expect": "up"},
            {"angle": 90, "ms": 200, "expect": "up"},
            {"angle": 90, "ms": 300, "expect": "right"},
            {"angle": 0, "ms": 500, "expect": "up"}]},
        {"name": "no flicker around the diagonal", "steps": [
            {"angle": 0, "ms": 500, "expect": "up"},
            {"angle": 50, "ms": 1000, "expect": "up"},
            {"angle": 60, "ms": 500, "expect": "right"},
            {"angle": 40, "ms": 1000, "expect": "right"},
            {"angle": 30, "ms": 500, "expect": "up"}]},
        {"name": "a short bump changes nothing", "steps": [
            {"angle": 0, "ms": 500, "expect": "up"},
            {"angle": 270, "ms": 200, "expect": "up"},
            {"angle": 0, "ms": 500, "expect": "up"}]},
        {"name": "flat keeps the last position", "steps": [
            {"angle": 270, "ms": 500, "expect": "left"},
            {"angle": 90, "lean": 85, "ms": 1000, "expect": "left"},
            {"angle": 90, "lean": 0, "ms": 500, "expect": "right"}]},
        {"name": "across zero degrees", "steps": [
            {"angle": 350, "ms": 500, "expect": "up"},
            {"angle": 10, "ms": 500, "expect": "up"},
            {"angle": 300, "ms": 500, "expect": "left"},
            {"angle": 180, "ms": 500, "expect": "down"}]},
    ]
    for sequence in follow:
        for step in sequence["steps"]:
            step["accelerometer"] = gravity(step["angle"], step.get("lean", 0))

    return {"measuredAngle": angles, "rotation": rotations, "scale": scales, "auto": follow}


# --- frame pipe ------------------------------------------------------------------------------

def frame_pipe() -> dict:
    def request(sequence, timeout, flags, magic=b"PWFQ", version=1, size=24):
        return struct.pack("<4sHHQII", magic, version, size, sequence, timeout, flags)

    def response(status, size, sequence=0, time=0, fmt=0, w=0, h=0, stride=0, matrix=0, rng=0,
                 magic=b"PWFS", version=1, header=64):
        return struct.pack("<4sHHIIQqIIIIIIQ", magic, version, header, status, size, sequence, time,
                           fmt, w, h, stride, matrix, rng, 0)

    def frame(w, h, stride, **changes):
        fields = dict(status=0, size=stride * h * 3 // 2, sequence=42, time=123456789012, fmt=1,
                      w=w, h=h, stride=stride, matrix=2, rng=1)
        fields.update(changes)
        return response(**fields)

    good = frame(1280, 720, 1280)
    return {
        "requests": [
            {"hex": request(0, 1000, 1).hex(), "lastSequence": 0, "timeoutMs": 1000, "inUse": True},
            {"hex": request(41, 50, 0).hex(), "lastSequence": 41, "timeoutMs": 50, "inUse": False},
        ],
        "invalidRequests": [
            {"why": "wrong magic", "hex": request(0, 0, 0, magic=b"XXXX").hex()},
            {"why": "unknown version", "hex": request(0, 0, 0, version=2).hex()},
            {"why": "wrong size", "hex": request(0, 0, 0, size=32).hex()},
        ],
        "responses": [
            {"hex": good.hex(), "status": 0, "payloadSize": 1382400, "sequence": 42, "time": 123456789012,
             "width": 1280, "height": 720, "stride": 1280, "matrix": 2, "range": 1},
            {"hex": frame(1920, 1080, 2048).hex(), "status": 0, "payloadSize": 3317760, "sequence": 42,
             "time": 123456789012, "width": 1920, "height": 1080, "stride": 2048, "matrix": 2, "range": 1},
            {"hex": response(1, 0).hex(), "status": 1, "payloadSize": 0},
            {"hex": response(2, 0).hex(), "status": 2, "payloadSize": 0},
        ],
        "invalidResponses": [
            {"why": "wrong magic", "hex": frame(1280, 720, 1280, magic=b"PWFQ").hex()},
            {"why": "unknown version", "hex": frame(1280, 720, 1280, version=2).hex()},
            {"why": "wrong header size", "hex": frame(1280, 720, 1280, header=60).hex()},
            {"why": "unknown status", "hex": response(3, 0).hex()},
            {"why": "picture without a frame", "hex": response(1, 100).hex()},
            {"why": "unknown format", "hex": frame(1280, 720, 1280, fmt=2).hex()},
            {"why": "odd width", "hex": frame(1281, 720, 1282).hex()},
            {"why": "odd height", "hex": frame(1280, 721, 1280).hex()},
            {"why": "width of zero", "hex": frame(0, 720, 1280).hex()},
            {"why": "too wide", "hex": frame(3842, 720, 3842).hex()},
            {"why": "too high", "hex": frame(1280, 2162, 1280).hex()},
            {"why": "stride smaller than the width", "hex": frame(1280, 720, 1278).hex()},
            {"why": "stride over 8192", "hex": frame(1280, 720, 8194).hex()},
            {"why": "size does not match", "hex": frame(1280, 720, 1280, size=1382399).hex()},
            {"why": "size far too large", "hex": frame(1280, 720, 1280, size=0xFFFFFFFF).hex()},
            {"why": "unknown matrix", "hex": frame(1280, 720, 1280, matrix=0).hex()},
            {"why": "unknown range", "hex": frame(1280, 720, 1280, rng=3).hex()},
        ],
    }


if __name__ == "__main__":
    write("pairing.json", pairing())
    write("framing.json", framing())
    write("geometry.json", geometry())
    write("frame-pipe.json", frame_pipe())
    print("Wrote pairing.json, framing.json, geometry.json, frame-pipe.json")
