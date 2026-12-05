import math
import os
import random
import struct
import wave

RATE = 22050
OUT = os.path.dirname(os.path.abspath(__file__))


def save(name, data, volume=0.9):
    peak = max(1e-6, max(abs(value) for value in data))
    scale = volume / peak
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as handle:
        handle.setnchannels(1)
        handle.setsampwidth(2)
        handle.setframerate(RATE)
        handle.writeframes(b"".join(struct.pack("<h", int(max(-1.0, min(1.0, value * scale)) * 32767)) for value in data))


def length(seconds):
    return int(seconds * RATE)


def noise(rng):
    return rng.random() * 2.0 - 1.0


def loop(data, fade_seconds=0.15):
    fade = length(fade_seconds)
    for index in range(fade):
        blend = index / fade
        data[index] = data[index] * blend + data[len(data) - fade + index] * (1.0 - blend)
    return data[:len(data) - fade]


def thunder(seed, seconds, crack):
    rng = random.Random(seed)
    data = []
    low = lower = 0.0
    for index in range(length(seconds)):
        t = index / RATE
        n = noise(rng)
        low += (n - low) * 0.09
        lower += (low - lower) * 0.025
        snap = n * max(0.0, 1.0 - t / 0.15) * crack
        roll = 0.6 + 0.4 * math.sin(t * 5.3 + math.sin(t * 1.7) * 3.0)
        rumble = lower * 10.0 * math.exp(-t * (1.6 / seconds) * 1.8) * roll * min(1.0, t * 12.0 + (0.3 if crack else 0.0))
        data.append(snap + rumble)
    tail = length(0.4)
    for index in range(tail):
        data[-tail + index] *= 1.0 - index / tail
    return data


def rain(seed, seconds, density, tone):
    rng = random.Random(seed)
    data = []
    low = 0.0
    for _ in range(length(seconds)):
        n = noise(rng)
        low += (n - low) * tone
        drop = (rng.random() - 0.5) * 0.9 if rng.random() < density else 0.0
        data.append(low * 0.5 + drop)
    return loop(data)


def wind(seed, seconds):
    rng = random.Random(seed)
    data = []
    low = lower = 0.0
    for index in range(length(seconds)):
        t = index / RATE
        low += (noise(rng) - low) * 0.04
        lower += (low - lower) * 0.08
        gust = 0.55 + 0.45 * math.sin(t * 0.9) * math.sin(t * 0.37 + 1.0)
        data.append(lower * gust)
    return loop(data, 0.5)


def zap(seed):
    rng = random.Random(seed)
    data = []
    for index in range(length(0.6)):
        t = index / RATE
        buzz = (1.0 if math.sin(t * 2 * math.pi * 120) > 0 else -1.0) * 0.25
        crackle = noise(rng) if rng.random() < 0.06 else 0.0
        data.append((buzz + crackle) * (0.6 + 0.4 * math.sin(t * 40)))
    return loop(data, 0.05)


def voice(rng, seconds, pitch, bend, rough):
    data = []
    phase = 0.0
    total = length(seconds)
    for index in range(total):
        t = index / total
        phase += (pitch + bend * math.sin(t * math.pi)) / RATE
        saw = 2.0 * (phase - math.floor(phase + 0.5))
        envelope = math.sin(t * math.pi) * (0.8 + 0.2 * math.sin(t * 40))
        data.append((saw * 0.6 + noise(rng) * rough * 0.4) * envelope)
    return data


def breath(rng, seconds):
    data = []
    low = 0.0
    total = length(seconds)
    for index in range(total):
        t = index / total
        low += (noise(rng) - low) * 0.12
        data.append(low * math.sin(t * math.pi) ** 2)
    return data


def screech(rng, seconds, pitch):
    data = []
    phase = 0.0
    total = length(seconds)
    for index in range(total):
        t = index / total
        phase += pitch * (1 + 0.25 * math.sin(t * 50)) * (1.2 - t * 0.5) / RATE
        tone = math.sin(phase * 2 * math.pi) + 0.5 * math.sin(phase * 4.03 * math.pi)
        data.append((tone * 0.5 + noise(rng) * 0.3) * min(1.0, t * 20) * (1 - t))
    return data


def clicks(rng, seconds, rate):
    data = []
    following = 0.0
    for index in range(length(seconds)):
        t = index / RATE
        if t >= following:
            following = t + (1.0 / rate) * (0.6 + rng.random() * 0.8)
        click = noise(rng) if following - t > 1.0 / rate - 0.004 else 0.0
        data.append(click + math.sin(t * 2 * math.pi * 55) * 0.15)
    return data


def chirp(rng, seconds, pitch, count):
    data = []
    slot = seconds / count
    phase = 0.0
    for index in range(length(seconds)):
        t = index / RATE
        local = (t % slot) / slot
        phase += pitch * (1 + local * 0.6) / RATE
        envelope = math.sin(local / 0.45 * math.pi) if local < 0.45 else 0.0
        data.append(math.sin(phase * 2 * math.pi) * envelope)
    return data


def engine(rng, seconds, pitch):
    data = []
    phase = 0.0
    low = 0.0
    total = length(seconds)
    for index in range(total):
        t = index / total
        phase += pitch * (1 + 0.15 * math.sin(t * 30)) / RATE
        pulse = 1.0 if phase % 1.0 < 0.3 else -0.4
        low += (noise(rng) - low) * 0.2
        data.append((pulse * 0.5 + low * 0.5) * min(1.0, t * 8) * min(1.0, (1 - t) * 8))
    return data


def squelch(rng, seconds):
    data = []
    low = 0.0
    phase = 0.0
    total = length(seconds)
    for index in range(total):
        t = index / total
        low += (noise(rng) - low) * 0.05
        phase += (180 + 260 * math.sin(t * math.pi * 3)) / RATE
        data.append((low * 3 + math.sin(phase * 2 * math.pi) * 0.3) * math.sin(t * math.pi) ** 0.5)
    return data


def rattle(rng, seconds, rate):
    data = []
    for index in range(length(seconds)):
        t = index / RATE
        gate = 1.0 if (t * rate) % 1.0 < 0.35 else 0.0
        data.append(noise(rng) * gate * min(1.0, t * 6) * min(1.0, (seconds - t) * 4))
    return data


def beeps(rng, seconds, pitch, count):
    data = []
    slot = seconds / count
    for index in range(length(seconds)):
        t = index / RATE
        on = 1.0 if (t % slot) / slot < 0.4 else 0.0
        square = 1.0 if math.sin(t * 2 * math.pi * pitch) > 0 else -1.0
        data.append((square * 0.4 + math.sin(t * math.pi * pitch) * 0.3) * on)
    return data


def scan_sound():
    data = []
    total = length(1.1)
    phase = 0.0
    for index in range(total):
        t = index / RATE
        sweep = 300 + 2200 * min(1.0, t / 0.35)
        phase += sweep / RATE
        body = math.sin(phase * 2 * math.pi) * max(0.0, 1.0 - t / 0.45) * 0.6
        ping = math.sin(t * 2 * math.pi * 1760) * math.exp(-(t - 0.4) * 7) * 0.5 if t > 0.4 else 0.0
        echo = math.sin(t * 2 * math.pi * 1760) * math.exp(-(t - 0.7) * 9) * 0.25 if t > 0.7 else 0.0
        data.append(body + ping + echo)
    return data


def alarm():
    data = []
    phase = 0.0
    for index in range(length(3.0)):
        t = index / RATE
        pitch = 520 + 380 * (0.5 + 0.5 * math.sin(t * 2 * math.pi * 1.4))
        phase += pitch / RATE
        square = 1.0 if math.sin(phase * 2 * math.pi) > 0 else -1.0
        data.append(square * 0.4 + math.sin(phase * 2 * math.pi) * 0.3)
    return data


def creatures():
    table = {
        "Hound": (lambda r: voice(r, 0.9, 70, 40, 0.6), lambda r: voice(r, 0.7, 140, 260, 0.4), lambda r: voice(r, 1.1, 95, 180, 0.8)),
        "Lurker": (lambda r: breath(r, 1.8), lambda r: voice(r, 1.4, 45, -20, 0.2), lambda r: screech(r, 1.2, 900)),
        "Watcher": (lambda r: clicks(r, 1.4, 3), lambda r: clicks(r, 1.0, 14), lambda r: clicks(r, 1.2, 28)),
        "Magpie": (lambda r: chirp(r, 0.9, 1600, 3), lambda r: chirp(r, 0.7, 2100, 5), lambda r: screech(r, 0.9, 1800)),
        "Rammer": (lambda r: engine(r, 1.6, 38), lambda r: engine(r, 1.2, 60), lambda r: engine(r, 1.4, 95)),
        "Leech": (lambda r: squelch(r, 0.8), lambda r: squelch(r, 0.6), lambda r: chirp(r, 0.6, 900, 6)),
        "Rattler": (lambda r: rattle(r, 1.5, 18), lambda r: rattle(r, 1.2, 30), lambda r: rattle(r, 1.4, 45)),
        "Sentinel": (lambda r: beeps(r, 1.2, 660, 2), lambda r: beeps(r, 0.9, 880, 4), lambda r: beeps(r, 1.2, 1320, 9)),
    }
    for kind, makers in table.items():
        for mood, make in zip(("idle", "alert", "chase"), makers):
            save(kind + "_" + mood, make(random.Random(kind + mood)), 0.75)


for wav in [name for name in os.listdir(OUT) if name.endswith(".wav")]:
    os.remove(os.path.join(OUT, wav))
save("thunder", thunder(7, 3.6, 0.9))
save("thunder2", thunder(21, 4.2, 0.7))
save("thunder_far", thunder(33, 5.0, 0.0), 0.7)
save("thunder_far2", thunder(45, 6.0, 0.0), 0.7)
save("rain", rain(5, 6.0, 0.004, 0.3), 0.5)
save("rain_heavy", rain(9, 6.0, 0.012, 0.45), 0.6)
save("wind", wind(13, 10.0), 0.6)
save("zap", zap(11), 0.7)
save("scan", scan_sound(), 0.7)
save("alarm", alarm(), 0.6)
creatures()
print("sounds:", len([name for name in os.listdir(OUT) if name.endswith(".wav")]))
