# Arrow tuning comparison

Tower ran the same fixtures before and after tuning. Each release held Right + Shoot for one tick and released Shoot on the next. Each early-flight fixture started a separate horizontal arrow at age 1 and stepped it once. Values are vertical velocity in pixels per tick, with positive values pointing down.

| Shot | Release before | Release after | Flight tick 2 before | Flight tick 2 after |
| --- | ---: | ---: | ---: | ---: |
| Open | 0.371 | 1.215 | 0.094 | 0.105 |
| Wide release | 0.000 | 1.844 | 0.000 | 0.000 |
| Solid wall | 0.000 | 0.000 | 0.000 | 0.000 |
| One-way from above | 0.000 | 0.000 | 0.000 | 0.000 |
| One-way from below | -0.371 | -1.215 | -0.094 | -0.105 |
| Horizontal wrap | 0.371 | 1.113 | 0.094 | 0.105 |
| Vertical wrap | 0.371 | 0.855 | 0.094 | 0.105 |

Gravity first accelerated a level arrow on tick 16 before tuning and tick 26 afterward. Both measured +0.078 px/tick on that step. The tick-2 assist-off control measured zero in both runs.

## Flying Eye edge shots

These horizontal shots ran with seeking disabled. Height is measured against the Flying Eye’s movement body at the tick of contact.

| Tip center | Before | After |
| --- | --- | --- |
| 1 px inside | Hit | Hit |
| 0.5 px above | Miss | Hit |
| 1.5 px above | Miss | Hit |
| 2.5 px above | Miss | Miss |

[Repeatable simulation checks](../../Source/Diagnostics/CoopDiagnostics.Arrows.cs) · [Shipped arrow settings](../../Config/arrows.json)
