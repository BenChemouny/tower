# Version 8 · Production encounter baseline

v67, 27,032 bytes. The Bell in High Belfry has three phases. The Sun Seal has five repeating beats, including Offering as beat four. The Collector uses the single Oculus. The reference includes Dawn Fist, the current audio mix and the presentation Director.

608 tests and the simulation checks passed. All nine D0 complete frame logs matched. The tenth trace comes from the v67 two-player Colossus recording in this commit. The managed adapter with jitter produced 1,499 common confirmed frames, zero differences, 54 slam frames, 101 sweep frames and three crushes on peer zero.

Use the D0 verification command for each recording and check traces.sha256 in the output directory. Reproduce the four-player native frames with the DesktopVK --capture-bosses command. Median and p95 submission times in microseconds on the RTX 4070 Ti SUPER were 269.5 / 389.9 for the Bell, 198.5 / 216.8 for the Colossus and 151.6 / 176.7 for the Collector. Timing and PNG files are review references.
