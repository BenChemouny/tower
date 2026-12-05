# Tower movement tuning, second pass

The same 340 input samples ran at 60 Hz across ten 34-tick scenarios in TowerFall and Tower. The input file and TowerFall trace matched the [first pass](movement-tuning-pass1.txt) byte for byte. **All 17 measurements with a positive TowerFall reference landed within ±50%.** The largest absolute gap fell from 61.50% for wave-dash distance to 46.45% for low slide-hop height.

## Before and after

“Before” is Tower after the first tuning pass. Distances are in native game pixels. Travel is absolute net horizontal displacement across the full trace, accounting for wrap. Rise is the maximum height above the spawn position. The signed gap is `100 × (Tower − TowerFall) / TowerFall`, calculated before rounding. D2 means the second Dodge press.

| Measurement | TowerFall (px) | Tower before (px) | Before gap | Tower after (px) | After gap |
| --- | ---: | ---: | ---: | ---: | ---: |
| Horizontal dash travel | 35.00 | 40.81 | +16.61% | 40.81 | +16.61% |
| Horizontal tap-cancel travel | 136.00 | 106.24 | −21.88% | 106.24 | −21.88% |
| Slide → Jump travel | 93.00 | 137.82 | +48.19% | 115.41 | +24.09% |
| **Slide → Jump rise** | **36.00** | **14.47** | **−59.81%** | **19.28** | **−46.45%** |
| Slide → Jump and D2 together travel | 93.00 | 137.82 | +48.19% | 115.41 | +24.09% |
| **Slide → Jump and D2 together rise** | **36.00** | **14.47** | **−59.81%** | **19.28** | **−46.45%** |
| Slide → D2 → Jump travel | 209.00 | 217.93 | +4.27% | 195.26 | −6.58% |
| Slide → D2 → Jump rise | 36.00 | 21.56 | −40.10% | 21.56 | −40.10% |
| Ledge stored-jump travel | 72.00 | 101.41 | +40.85% | 84.64 | +17.56% |
| Ledge stored-jump rise | 33.00 | 21.56 | −34.66% | 21.56 | −34.66% |
| **Buffered wave-dash travel** | **93.00** | **150.20** | **+61.50%** | **123.83** | **+33.15%** |
| Wall cancel at +1 tick travel | 91.00 | 98.45 | +8.19% | 87.63 | −3.70% |
| Wall cancel at +1 tick rise | 44.00 | 42.89 | −2.51% | 42.89 | −2.51% |
| Wall follow-up at +5 ticks travel | 56.00 | 80.02 | +42.90% | 72.87 | +30.13% |
| Wall follow-up at +5 ticks rise | 29.00 | 29.12 | +0.43% | 29.12 | +0.43% |
| Wall Jump and D2 together travel | 109.00 | 97.74 | −10.33% | 87.84 | −19.41% |
| Wall Jump and D2 together rise | 54.00 | 41.45 | −23.25% | 41.45 | −23.25% |

In the wave-dash trace, rise from spawn is 0.00 px in both games, so its percentage is undefined. Tower jumps from the floor on tick 15 in both passes. TowerFall lands and continues along the floor. In the +5-tick wall trace, TowerFall cancels its dodge on the second press. Tower's four-tick follow-up window has already expired.

## Tuning changes

| Setting | Before | After |
| --- | ---: | ---: |
| `HyperVerticalSpeedPercent` | 80% | 94% |
| `AirBoostDrag` | 5 | 20 |
| Movement Lab slide roof Y | 169 px | 165 px |

The higher vertical multiplier adds lift to the low slide hop. Air boost drag reduces horizontal carry across the boosted air routes. Raising the slide roof preserves clearance for the low hop in Movement Lab. The separate tap-cancel jump still rises 2.28 px higher in the comparison trace. [Player settings](../../Config/player.json) · [Movement Lab level](../../Levels/training/movement-lab.json)

## Verification

- The comparison runner at `/home/bbo/Source/Monogame/Test/MovementComparison/compare.py` confirmed all 340 input samples in both traces. The shared `inputs.csv` SHA-256 is `410806cb6acd3fb92e613c082b19014b98779d4ed7097c0b8f8de285cd8efecd`.
- The build, simulation diagnostics, 42 focused movement tests, and both loopback and jitter rollback runs passed. The replay verifier matched all 36 frames in a first-pass slide recording and all 660 frames in the shipped solo replay.
- The full suite passed 65 of 66 tests. The existing `pve/world1/world1-2` level fingerprint mismatch is the sole failure.
