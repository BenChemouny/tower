#!/usr/bin/env python3
"""Run two Tower peers through a seeded UDP proxy and compare verified confirmed snapshots."""
import argparse
import heapq
import itertools
import json
from pathlib import Path
import random
import selectors
import socket
import subprocess
import time

PROFILES = {
    # Added RTT ms, jitter per direction ms, loss per direction, outage range in seconds.
    "loopback": (0, 0, 0, None),
    "typical": (60, 5, .01, None),
    "jitter": (120, 15, .03, None),
    "stress": (200, 30, .05, None),
    "burst": (120, 15, .03, (3.5, 3.75)),
}


DEFAULT_PROFILES = list(PROFILES)
PROFILES.update({
    **{f"ready-band-{band}": (rtt, 3, 0, None)
       for band, rtt in enumerate((12, 68, 114, 160, 210, 260, 320))},
    "ready-loss": (230, 13, .04, None),
    "ready-burst": (280, 16, .05, (1.1, 1.25)),
})

def endpoint():
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind(("127.0.0.1", 0))
    sock.setblocking(False)
    return sock


def read_result(stdout):
    return json.loads(next(line for line in reversed(stdout.splitlines()) if line.startswith("{")))


def compare(a, b, minimum):
    peers = [path.read_text().splitlines() for path in (a, b)]
    common = min(map(len, peers))
    if common < minimum:
        raise RuntimeError(f"Only {common} common confirmed frames, expected {minimum}.")
    for left, right in zip(*peers):
        if left != right:
            frame, local_hash, local = left.split()
            _, remote_hash, remote = right.split()
            words = [i // 8 for i in range(0, len(local), 8)
                     if local[i:i + 8] != remote[i:i + 8]]
            raise RuntimeError(f"First mismatch at frame {frame}: {local_hash} vs {remote_hash}. "
                               f"Snapshot word offsets: {words[:24]}")
    return common


def run(dll, out, name, ticks, managed, ready_check=False, wave_fixture=False, peer_dll=None, boss_fixture=False,
        colossus_fixture=False, collector_fixture=False):
    rtt, jitter, loss, outage = PROFILES[name]
    rng = random.Random(66031)
    output = out / name
    output.mkdir(parents=True, exist_ok=True)
    peers = []
    ports = [endpoint(), endpoint()]
    destinations = [sock.getsockname() for sock in ports]
    for sock in ports:
        sock.close()
    queue, serial = [], itertools.count()
    counts = {"received": 0, "dropped": 0, "forwarded": 0}
    with endpoint() as proxy_a, endpoint() as proxy_b, selectors.DefaultSelector() as selector:
        proxies = (proxy_a, proxy_b)
        for i, proxy in enumerate(proxies):
            selector.register(proxy, selectors.EVENT_READ, i)
        timer = time.monotonic()
        try:
            for i, build in enumerate((dll, peer_dll or dll)):
                remote_port = proxies[i].getsockname()[1]
                args = ["dotnet", str(build), "--test-peer", str(i), str(destinations[i][1]),
                        f"127.0.0.1:{remote_port}", str(ticks), str(output / f"peer{i}.replay")]
                if wave_fixture:
                    args.append("--wave-fixture")
                if boss_fixture:
                    args.append("--boss-fixture")
                if colossus_fixture:
                    args.extend(["--level", str(Path(__file__).resolve().parents[1] / "Levels/pve/world1/world1-5.json")])
                if collector_fixture:
                    args.extend(["--level", str(Path(__file__).resolve().parents[1] / "Levels/pve/world1/world1-6.json")])
                if managed:
                    args.append("--managed-adapter")
                if ready_check:
                    args.append("--ready-check")
                peers.append(subprocess.Popen(args, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True))

            while any(proc.poll() is None for proc in peers):
                now = time.monotonic()
                if now - timer > ticks / 60 + (42 if ready_check else 22):
                    raise TimeoutError(f"Timed out running {name}.")
                while queue and queue[0][0] <= now:
                    _, _, i, payload = heapq.heappop(queue)
                    proxies[1 - i].sendto(payload, destinations[1 - i])
                    counts["forwarded"] += 1
                timeout = min(.005, max(0, queue[0][0] - now)) if queue else .005
                for key, _ in selector.select(timeout):
                    payload, sender = key.fileobj.recvfrom(8192)
                    i = key.data
                    if sender != destinations[i]:
                        continue
                    counts["received"] += 1
                    elapsed = now - timer
                    if rng.random() < loss or (outage and outage[0] <= elapsed < outage[1]):
                        counts["dropped"] += 1
                        continue
                    delay = max(0, rtt / 2 + rng.uniform(-jitter, jitter)) / 1000
                    heapq.heappush(queue, (time.monotonic() + delay, next(serial), i, payload))

            network = []
            for i, process in enumerate(peers):
                stdout, stderr = process.communicate()
                (output / f"peer{i}.log").write_text(stdout + stderr)
                if process.returncode:
                    raise RuntimeError(f"{name} peer {i} failed: {stdout}{stderr}")
                network.append(read_result(stdout))
        finally:
            for process in peers:
                if process.poll() is None:
                    process.kill()
                    process.communicate()

    coverage = []
    for i, build in enumerate((dll, peer_dll or dll)):
        args = ["dotnet", str(build), "--verify-replay", str(output / f"peer{i}.replay"),
                str(output / f"peer{i}.frames")]
        if not wave_fixture and not boss_fixture and not colossus_fixture and not collector_fixture:
            args.append("--require-coverage")
        result = subprocess.run(args, capture_output=True, text=True, timeout=20)
        (output / f"replay{i}.log").write_text(result.stdout + result.stderr)
        if result.returncode:
            raise RuntimeError(f"{name} replay {i} failed: {result.stdout}{result.stderr}")
        coverage.append(read_result(result.stdout))
        if collector_fixture and not all(coverage[-1][field] for field in ("StoredFrames", "LockedFrames", "EnemyShots", "ExposedFrames")):
            raise RuntimeError(f"{name} did not confirm storage, lock, release and overload: {coverage[-1]}")
        if colossus_fixture and not all(coverage[-1][field] for field in ("BossSlamFrames", "ArmoredFrames", "SweepFrames", "Crushed")):
            raise RuntimeError(f"{name} did not confirm the slam, armor, sweep and crush: {coverage[-1]}")
        if boss_fixture and (not coverage[-1]["BossOverlapFrames"] or not coverage[-1]["BossSlamFrames"]
                             or not coverage[-1]["BellWaves"] or not coverage[-1]["CoreFrames"]):
            raise RuntimeError(f"{name} did not confirm the swinging volley, strike, wave and exposed core: {coverage[-1]}")
        if not wave_fixture and not boss_fixture and not colossus_fixture and not collector_fixture and peer_dll is None and not coverage[-1]["dashShotFrames"]:
            raise RuntimeError(f"{name} peer {i} did not confirm a dash-cancel shot.")
        if wave_fixture and not coverage[-1]["WavesCleared"]:
            raise RuntimeError(f"{name} peer {i} did not clear both confirmed waves.")
        if wave_fixture and not coverage[-1]["EnemyShots"]:
            raise RuntimeError(f"{name} peer {i} did not confirm a Flying Eye shot.")

    common = compare(output / "peer0.frames", output / "peer1.frames", ticks - 35)
    if ready_check:
        a, b = network
        fields = ("ReadyProfile", "ReadyRtt", "ReadyLossPercent", "InputDelay", "Prediction")
        if any(a[key] is None or a[key] != b[key] for key in fields):
            raise RuntimeError(f"{name} peers disagreed on the ready profile.")
        band = a["ReadyProfile"]
        config_path = Path("Config/network.json")
        if not config_path.is_file():
            config_path = dll.parent / "Config" / "network.json"
        profiles = json.loads(config_path.read_text())["Profiles"]
        if not 0 <= band < len(profiles):
            raise RuntimeError(f"{name} selected an unknown profile.")
        selected = profiles[band]
        if (selected["InputDelayTicks"], selected["RollbackWindowTicks"]) != (a["InputDelay"], a["Prediction"]):
            raise RuntimeError(f"{name} did not start with its negotiated settings.")
        measured_band = next(i for i, profile in enumerate(profiles)
                             if profile["MaxRttMs"] is None or a["ReadyRtt"] <= profile["MaxRttMs"])
        expected_band = next((i for i in range(measured_band, len(profiles))
                              if a["ReadyLossPercent"] <= profiles[i]["MaxLossPercent"]), len(profiles) - 1)
        if band != expected_band or (name.startswith("ready-band-") and band != int(name[-1])):
            raise RuntimeError(f"{name} selected profile {band} at {a['ReadyRtt']} ms, "
                               f"{a['ReadyLossPercent']}% loss.")
        if name == "ready-loss" and band <= measured_band:
            raise RuntimeError("The loss scenario did not promote the RTT profile.")
        if loss and a["ReadyLossPercent"] == 0:
            raise RuntimeError(f"{name} did not measure any loss.")
    # Input delay can absorb a mild impairment without triggering rollback.
    if not ready_check and name in {"stress", "burst"} and not any(peer["Rollbacks"] for peer in network):
        raise RuntimeError(f"{name} never rolled back.")
    return {"profile": name, "common_confirmed": common, "mismatches": 0, "network": network,
            "packets": counts, "coverage": coverage}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dll", type=Path, required=True)
    parser.add_argument("--peer-dll", type=Path,
                        help="optional Tower.dll from a second build for mixed-build parity")
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--ticks", type=int, default=900)
    parser.add_argument("--profiles", nargs="+", choices=PROFILES, default=DEFAULT_PROFILES)
    parser.add_argument("--managed-adapter", action="store_true",
                        help="test Steam's GekkoNet adapter and framing over a local UDP test wire")
    parser.add_argument("--ready-check", action="store_true",
                        help="negotiate a profile before starting rollback on each peer")
    parser.add_argument("--wave-fixture", action="store_true",
                        help="test two authored waves and slot reuse, plus a host retry at 1200 ticks or more")
    parser.add_argument("--boss-fixture", action="store_true",
                        help="exercise all three Bell Eye phases with a saved custom swing duration (use 900+ ticks)")
    parser.add_argument("--colossus-fixture", action="store_true",
                        help="exercise the Cathedral Colossus room with moving fists and armor")
    parser.add_argument("--collector-fixture", action="store_true",
                        help="exercise capture, aimed releases and overload in the Collector room (use 1100+ ticks)")
    args = parser.parse_args()
    if sum((args.boss_fixture, args.wave_fixture, args.colossus_fixture, args.collector_fixture)) > 1:
        parser.error("Choose one arena fixture.")
    if args.ticks < 300:
        parser.error("--ticks must be at least 300")
    args.out.mkdir(parents=True, exist_ok=True)
    dll = args.dll.resolve()
    peer_dll = args.peer_dll.resolve() if args.peer_dll else None
    for build in dict.fromkeys((dll, peer_dll or dll)):
        subprocess.run(["dotnet", str(build), "--check-simulation"], check=True, timeout=20)
    results = []
    for name in args.profiles:
        result = run(dll, args.out.resolve(), name, args.ticks, args.managed_adapter,
                     args.ready_check, args.wave_fixture, peer_dll, args.boss_fixture, args.colossus_fixture, args.collector_fixture)
        print(json.dumps(result), flush=True)
        results.append(result)
        (args.out / "summary.json").write_text(json.dumps(results, indent=2) + "\n")


if __name__ == "__main__":
    main()
