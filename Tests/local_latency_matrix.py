"""Run the Direct UDP latency matrix and compare both peers' confirmed snapshots."""

import argparse
from concurrent.futures import ThreadPoolExecutor
from itertools import product
import json
from pathlib import Path
import socket
import subprocess
from tempfile import TemporaryDirectory


def check(dll, case):
    latency, delay, rollback = case
    with TemporaryDirectory(prefix="tower-latency-") as directory:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as a, socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as b:
            for sock in (a, b):
                sock.bind(("127.0.0.1", 0))
            ports = [sock.getsockname()[1] for sock in (a, b)]

        replays = [Path(directory) / f"peer-{slot}.replay" for slot in range(2)]
        peers, stats, snapshots = [], [], []
        try:
            for slot, replay in enumerate(replays):
                peers.append(subprocess.Popen([
                    "dotnet", dll, "--test-peer", str(slot), str(ports[slot]),
                    f"127.0.0.1:{ports[1-slot]}", "360", str(replay),
                    "--outbound-delay-ms", str(latency), "--input-delay", str(delay),
                    "--rollback-window", str(rollback),
                ], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True))
            for peer, replay in zip(peers, replays):
                output, _ = peer.communicate(timeout=28)
                if peer.returncode:
                    raise RuntimeError(output)
                status = json.loads(next(line for line in output.splitlines() if line.startswith("{")))
                if (status["InputDelay"], status["Prediction"]) != (delay, rollback):
                    raise RuntimeError(f"Unexpected settings: {status}")
                if status["AveragePing"] < 2 * latency - 20:
                    raise RuntimeError(f"Unexpected RTT: {status}")
                stats.append(status)
                frames = replay.with_suffix(".frames")
                subprocess.run(["dotnet", dll, "--verify-replay", str(replay), str(frames)],
                               check=True, capture_output=True, timeout=15)
                snapshots.append(frames.read_bytes().splitlines())
        finally:
            for peer in peers:
                if peer.poll() is None:
                    peer.kill()
                    peer.communicate()

        confirmed = min(map(len, snapshots))
        if confirmed < 320 or snapshots[0][:confirmed] != snapshots[1][:confirmed]:
            raise RuntimeError(f"Peers did not agree on the confirmed replay ({confirmed} shared frames)")
        return dict(latency_per_direction_ms=latency, input_delay_ticks=delay,
                    rollback_window_ticks=rollback, matching_confirmed_frames=confirmed, peers=stats)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dll", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--jobs", type=int, default=3)
    args = parser.parse_args()
    cases = list(product((100, 150), (2, 4, 6), (10, 14, 18)))

    def run(case):
        try:
            result = check(str(args.dll.resolve()), case)
        except (RuntimeError, subprocess.SubprocessError) as error:
            result = dict(latency_per_direction_ms=case[0], input_delay_ticks=case[1],
                          rollback_window_ticks=case[2], error=str(error))
        print(json.dumps(result), flush=True)
        return result

    with ThreadPoolExecutor(args.jobs) as pool:
        results = list(pool.map(run, cases))
    args.output.write_text(json.dumps(results, indent=2) + "\n")
    return int(any("error" in result for result in results))


if __name__ == "__main__":
    raise SystemExit(main())
