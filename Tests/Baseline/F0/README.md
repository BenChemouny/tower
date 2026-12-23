# Version 9 · Collector baseline

The v73 state is 27,032 bytes. World 1–6 uses one Wisp Lantern. Reaching the charge threshold immediately ejects its load and opens the glass. Stored weapons and accumulated charge are distinct. Bow deaths and revivals use the v73 inventory rules. The game ships with effects only.

All 708 tests, the simulation checks and the previous archived traces passed. The managed Collector jitter run had 1,198 common confirmed frames and zero mismatches. The two native frames come from DesktopVK's boss capture at frame 40. The JSON here is the original room for comparison.

The three solo recordings are full controller clears. The co-op recording comes from the managed two-peer harness. See the D0 verification procedure. Run it for all v42 and later fixtures in Tests/Baseline, then check traces.sha256 in the output directory.

The counts in controls.csv use the four original ShippedRoomCanBeClearedWithControls cases at this commit. The mixed team is bow, spear, Chakram, bow in slot order. Times are ticks including the wave intro. Unarmed ticks count recovery frames when no live player holds a compatible weapon. A projectile may already be in flight. The solo aim tolerance, cadence and evasion inputs were (16,10,26), (10,15,24) and (16,5,26). The mixed team used (22,6,28). These measure reproducibility of scripted controls, not human difficulty.
