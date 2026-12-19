# Version 7 · Presentation baseline

The desktop command below captures the three shipped encounters in phase two at native resolution. It uses four stationary players for Bell and Colossus, and the three-player Mixed scenario for Collector. Frame 40 of each is checked in. Re-run the same probe for visual comparisons. PNGs are review references since drivers can differ.

```sh
dotnet build Tower.sln
env SDL_VIDEODRIVER=x11 dotnet Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll --capture-bosses /tmp/tower-reference
```

On the RTX 4070 Ti SUPER with DesktopVK, the first 20 frames warmed assets. The following 120 measured feedback and native arena draw submission in microseconds. These timings exclude PNG encoding, UI, audio, simulation and GPU completion.

| Room | Median | p95 |
| --- | ---: | ---: |
| High Belfry | 244.0 | 366.5 |
| Cathedral Colossus | 160.3 | 175.2 |
| The Collector | 91.3 | 113.3 |

The current v66 snapshot is 27,032 bytes. For every fixture below, run the desktop command with `--verify-replay <fixture> <output-directory>/<filename>.frames`, then check traces.sha256 in the output directory. The manifest pins complete frame logs. The archived v7 capture still requires its original executable.

D0 passed all 572 standard tests with the native bridge, simulation checks, nine fixture replays and a managed Collector jitter run with 1,099 shared confirmed frames and zero mismatches. Boss presentation used attached health bars, general-purpose impact events, one-shot audio, static scene lighting and a shared wave banner. The three shipped encounters had no score. Ouroboros was a simulation trial.
