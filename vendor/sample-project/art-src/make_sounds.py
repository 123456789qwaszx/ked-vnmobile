#!/usr/bin/env python3
# 견본 「모래 시장」의 소리를 짓는다 — sample-project/assets/audio/에 WAV로 낸다(D17 — docs/PLAN_player.md §7.7).
#
# 받아 온 소리는 쓰지 않는다 — 견본은 공개 저장소에 원본째 실린다. 이 스크립트가 소리의 정본이다(그림의 make_shapes.py와 같다).
# 파이썬 기본 도구만 쓴다(wave · math · random). 같은 씨앗이라 몇 번을 돌려도 같은 바이트가 나온다.
#
#   python3 sample-project/art-src/make_sounds.py
#
# 내는 것(모노 · 22050 Hz · 16비트 — 플레이어는 WAV만 읽는다):
#   bazaar_theme.wav    배경 음악 — 시장의 한낮. 오드 같은 뜯는 소리(Karplus-Strong) · 낮은 드론 · 북. 24초, 끊김 없이 되풀이된다
#   sfx_whoosh.wav      장면이 바뀔 때 — 바람이 스치는 소리
#   sfx_chime.wav       선택지가 뜰 때 — 맑은 종 두 번
#   sfx_surprise.wav    인물이 놀랄 때 — 위로 튀는 소리

import math
import os
import random
import struct
import wave

RATE = 22050
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', 'assets', 'audio')


# ── 쓰기 ──────────────────────────────────────────────────────────────

def write(name, samples, peak_db=-3.0):
    """표본(-1 ~ 1의 float)을 가장 큰 소리가 peak_db가 되게 맞춰 16비트 모노 WAV로 쓴다."""
    peak = max(1e-9, max(abs(s) for s in samples))
    gain = (10 ** (peak_db / 20.0)) / peak
    frames = b''.join(struct.pack('<h', max(-32767, min(32767, int(round(s * gain * 32767))))) for s in samples)

    path = os.path.join(OUT, name)
    with wave.open(path, 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(frames)

    print(f'{name}: {len(samples) / RATE:.2f}s · {os.path.getsize(path):,} bytes')


def silence(seconds):
    return [0.0] * int(seconds * RATE)


def mix_into(buffer, sound, at_seconds, gain=1.0):
    start = int(at_seconds * RATE)
    for i, s in enumerate(sound):
        j = start + i
        if j >= len(buffer):
            break
        buffer[j] += s * gain


def envelope(samples, attack, release):
    """앞은 attack초에 걸쳐 커지고, 끝은 release초에 걸쳐 사라진다 — 딸깍 소리를 막는다."""
    n = len(samples)
    a = max(1, int(attack * RATE))
    r = max(1, int(release * RATE))
    for i in range(min(a, n)):
        samples[i] *= i / a
    for i in range(min(r, n)):
        samples[n - 1 - i] *= i / r
    return samples


def freq(note):
    """미디 음 번호 → 진동수."""
    return 440.0 * 2 ** ((note - 69) / 12.0)


# ── 소리의 재료 ─────────────────────────────────────────────────────────

def pluck(note, seconds, rng, brightness=0.5):
    """뜯는 줄 — Karplus-Strong. 오드 · 사즈 같은 소리."""
    period = max(2, int(round(RATE / freq(note))))
    line = [rng.uniform(-1, 1) for _ in range(period)]
    out = []
    keep = 0.996
    for i in range(int(seconds * RATE)):
        a = line[i % period]
        b = line[(i + 1) % period]
        value = keep * (brightness * a + (1 - brightness) * (a + b) * 0.5)
        line[i % period] = value
        out.append(a)
    return envelope(out, 0.002, 0.05)


def drone(seconds, rng):
    """낮게 깔리는 소리 — D2와 A2, 천천히 숨 쉬듯 커졌다 작아진다."""
    out = []
    d, a = freq(38), freq(45)
    for i in range(int(seconds * RATE)):
        t = i / RATE
        breath = 0.75 + 0.25 * math.sin(2 * math.pi * t / seconds * 2)   # 한 바퀴에 두 번 — 되풀이해도 이어진다
        value = math.sin(2 * math.pi * d * t) + 0.5 * math.sin(2 * math.pi * a * t) + 0.15 * math.sin(2 * math.pi * 2 * d * t)
        out.append(value * breath)
    return out


def dum(rng):
    """북의 가운데 — 낮은 소리가 아래로 미끄러진다."""
    out = []
    phase = 0.0
    for i in range(int(0.35 * RATE)):
        t = i / RATE
        f = 110 * math.exp(-t * 9) + 55
        phase += 2 * math.pi * f / RATE
        out.append(math.sin(phase) * math.exp(-t * 11))
    return envelope(out, 0.001, 0.02)


def tek(rng):
    """북의 가장자리 — 짧게 튀는 소리."""
    out = []
    last = 0.0
    for i in range(int(0.08 * RATE)):
        t = i / RATE
        noise = rng.uniform(-1, 1)
        high = noise - last   # 거친 소리만 남긴다
        last = noise
        out.append((0.6 * high + 0.4 * math.sin(2 * math.pi * 1800 * t)) * math.exp(-t * 60))
    return envelope(out, 0.0005, 0.01)


def bell(note, seconds):
    """맑은 종 — 배음이 비껴 있는 사인 몇."""
    f = freq(note)
    parts = [(1.0, 1.0, 3.0), (2.76, 0.45, 5.0), (5.4, 0.25, 8.0), (8.93, 0.12, 12.0)]
    out = []
    for i in range(int(seconds * RATE)):
        t = i / RATE
        out.append(sum(g * math.sin(2 * math.pi * f * r * t) * math.exp(-t * d) for r, g, d in parts))
    return envelope(out, 0.002, 0.08)


# ── 배경 음악 ─────────────────────────────────────────────────────────

def bazaar_theme():
    rng = random.Random(20261211)

    bpm = 100
    beat = 60.0 / bpm
    bars = 10
    length = bars * 4 * beat   # 24초

    music = silence(length)

    # 낮은 드론
    mix_into(music, drone(length, rng), 0.0, 0.18)

    # 북 — 둠 · 텍 텍 · 둠 · 텍 (한 마디에 네 박)
    for bar in range(bars):
        start = bar * 4 * beat
        mix_into(music, dum(rng), start + 0 * beat, 0.55)
        mix_into(music, tek(rng), start + 1 * beat, 0.30)
        mix_into(music, tek(rng), start + 1.5 * beat, 0.20)
        mix_into(music, dum(rng), start + 2 * beat, 0.45)
        mix_into(music, tek(rng), start + 3 * beat, 0.30)
        if bar % 2 == 1:
            mix_into(music, tek(rng), start + 3.5 * beat, 0.22)

    # 가락 — D 프리지안 도미넌트(D Eb F# G A Bb C). (박 위치, 음, 길이[박])
    D4, Eb4, Fs4, G4, A4, Bb4, C5, D5 = 62, 63, 66, 67, 69, 70, 72, 74
    phrase_a = [(0, D4, 1), (1, Eb4, 0.5), (1.5, Fs4, 0.5), (2, G4, 1), (3, Fs4, 0.5), (3.5, Eb4, 0.5),
                (4, D4, 1.5), (5.5, A4, 0.5), (6, G4, 1), (7, Fs4, 1)]
    phrase_b = [(0, A4, 1), (1, Bb4, 0.5), (1.5, A4, 0.5), (2, G4, 0.5), (2.5, Fs4, 0.5), (3, G4, 1),
                (4, A4, 0.5), (4.5, C5, 0.5), (5, Bb4, 0.5), (5.5, A4, 0.5), (6, G4, 0.5), (6.5, Fs4, 0.5), (7, Eb4, 1)]
    phrase_c = [(0, D5, 1), (1, C5, 0.5), (1.5, Bb4, 0.5), (2, A4, 1), (3, G4, 0.5), (3.5, Fs4, 0.5),
                (4, G4, 1), (5, Fs4, 0.5), (5.5, Eb4, 0.5), (6, D4, 2)]

    # 두 마디씩 — 첫 두 마디는 북과 드론만(들어오는 자리), 마지막 두 마디는 첫 가락으로 돌아와 처음에 이어진다.
    plan = [(2, phrase_a), (4, phrase_b), (6, phrase_c), (8, phrase_a)]
    for bar, phrase in plan:
        for at, note, beats in phrase:
            seconds = min(beats * beat + 0.4, length - (bar * 4 + at) * beat - 0.05)
            if seconds <= 0.05:
                continue
            mix_into(music, pluck(note, seconds, rng, brightness=0.55), (bar * 4 + at) * beat, 0.5)

    # 되풀이할 때 이음매가 들리지 않게 — 끝을 아주 짧게 줄이고 앞을 아주 짧게 키운다(드론은 한 바퀴에 맞춰 이어진다).
    return envelope(music, 0.01, 0.01)


# ── 효과음 ───────────────────────────────────────────────────────────

def whoosh():
    """바람이 스친다 — 거른 잡음이 커졌다 작아지며 위로 쓸려 간다."""
    rng = random.Random(7)
    seconds = 0.7
    out = []
    low = 0.0
    for i in range(int(seconds * RATE)):
        t = i / seconds / RATE
        shape = math.sin(math.pi * t) ** 1.5
        cutoff = 0.02 + 0.25 * t   # 갈수록 밝아진다
        low += cutoff * (rng.uniform(-1, 1) - low)
        out.append(low * shape)
    return envelope(out, 0.01, 0.05)


def chime():
    """선택지가 뜬다 — 종 두 번(A5 → D6)."""
    out = silence(1.1)
    mix_into(out, bell(81, 0.9), 0.0, 0.8)
    mix_into(out, bell(86, 0.9), 0.14, 0.9)
    return envelope(out, 0.001, 0.1)


def surprise():
    """놀란다 — 짧게 위로 튀는 소리."""
    seconds = 0.32
    out = []
    phase = 0.0
    for i in range(int(seconds * RATE)):
        t = i / RATE
        f = 380 + 900 * (t / seconds) ** 0.6
        phase += 2 * math.pi * f / RATE
        wobble = 1 + 0.08 * math.sin(2 * math.pi * 30 * t)
        out.append((math.sin(phase) + 0.3 * math.sin(2 * phase)) * wobble * math.exp(-t * 6))
    return envelope(out, 0.002, 0.04)


def main():
    os.makedirs(OUT, exist_ok=True)
    write('bazaar_theme.wav', bazaar_theme(), peak_db=-6.0)
    write('sfx_whoosh.wav', whoosh())
    write('sfx_chime.wav', chime())
    write('sfx_surprise.wav', surprise())


if __name__ == '__main__':
    main()
