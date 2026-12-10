# -*- coding: utf-8 -*-
"""离线把一段 wav 按实时速度喂给 GtaSub 引擎，打印字幕/候选事件，用来判断"识别不出来"是素材问题还是链路问题。

用法: python probe_engine.py <wav> [秒数]
"""
import json, os, struct, subprocess, sys, threading, time, queue
import numpy as np
import soundfile as sf

APP = os.environ.get("PROBE_APP", r"E:\xl\Veyra-2.2.4\GameSub\app")
RES = os.environ.get("PROBE_RES", r"E:\xl\Veyra-2.2.4\GameSub\resources.gtasub.json")
PY = os.environ.get("PROBE_PY", r"E:\xl\Veyra-2.2.4\GameSub\runtime\python.exe")

MAGIC = 0x52534156
T_CONFIG, T_AUDIO, T_GAP = 1, 3, 5
CHUNK = 2048


def frame(kind, epoch, playout_us, payload=b""):
    return struct.pack("<IIQqII", MAGIC, kind, epoch, playout_us, len(payload), 0) + payload


def main():
    wav = sys.argv[1]
    secs = float(sys.argv[2]) if len(sys.argv) > 2 else 30.0
    y, sr = sf.read(wav, dtype="float32", always_2d=True)
    y = y.mean(axis=1)
    if sr != 16000:
        n = int(round(len(y) * 16000 / sr))
        y = np.interp(np.linspace(0, len(y) - 1, n), np.arange(len(y)), y).astype("float32")
    peak = float(np.max(np.abs(y))) or 1.0
    print("wav=%s  %.2fs  peak=%.3f  rms=%.4f" % (wav, len(y) / 16000, peak, float(np.sqrt((y ** 2).mean()))))

    mode = sys.argv[3] if len(sys.argv) > 3 else "res"
    if mode == "single":
        args = [PY, "-X", "utf8", "-u", "-m", "gamesub", "--db", r"E:\xl\Veyra\GameSub\Radio_library_CHS.sqlite",
                "--config", r"E:\xl\Veyra\GameSub\engine.json", "veyra-worker"]
    else:
        args = [PY, "-X", "utf8", "-u", "-m", "gamesub", "--resources", RES, "--language", "zh-Hans"]
        if os.environ.get("PROBE_CFG"):
            args += ["--config", os.environ["PROBE_CFG"]]
        args.append("veyra-worker")

    p = subprocess.Popen(
        args,
        cwd=APP, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
        env={**__import__("os").environ, "PYTHONPATH": APP, "PYTHONIOENCODING": "utf-8"},
    )

    def pump(stream, tag):
        for raw in iter(stream.readline, b""):
            line = raw.decode("utf-8", "replace").rstrip()
            if not line:
                continue
            if '"event":"credit"' in line or '"event": "credit"' in line:
                continue
            print("%s %s" % (tag, line), flush=True)
    threading.Thread(target=pump, args=(p.stdout, "[out]"), daemon=True).start()
    threading.Thread(target=pump, args=(p.stderr, "[err]"), daemon=True).start()

    cfg = json.dumps({"offset_ms": 0, "caption_size": 1, "caption_position": 2,
                      "sample_rate": 16000, "channels": 2, "channel_mask": 3,
                      "sample_format": "f32le"}).encode()
    p.stdin.write(frame(T_CONFIG, 1, 0, cfg))
    p.stdin.flush()

    t0 = time.time()
    sent = 0
    while time.time() - t0 < secs:
        i = 0
        while i < len(y) and time.time() - t0 < secs:
            d = y[i:i + CHUNK]
            if len(d) < CHUNK:
                d = np.pad(d, (0, CHUNK - len(d)))
            playout = int(sent / 16000.0 * 1e6)
            p.stdin.write(frame(T_AUDIO, 1, playout, d.astype("<f4").tobytes()))
            p.stdin.flush()
            sent += len(d)
            i += CHUNK
            nxt = t0 + sent / 16000.0
            if nxt > time.time():
                time.sleep(nxt - time.time())
    print("sent %.1fs audio" % (sent / 16000.0))
    p.stdin.close()
    try:
        p.wait(10)
    except Exception:
        p.kill()


if __name__ == "__main__":
    main()