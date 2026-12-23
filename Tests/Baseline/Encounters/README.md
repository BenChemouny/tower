# Boss input recordings

Each numbered file contains a duration in 60 Hz ticks followed by a decimal controller mask per occupied slot. The headless tests and DesktopVK capture play the same inputs. The scripts were found by exploring movement and firing inputs in the game simulation. They measure reachability and reproducibility. Use human playtests to judge difficulty.

- Room 4 starts on High Belfry wave three with fresh supplies. Room 5 starts on the first wave of Cathedral Colossus. Each Colossus clear includes a stomp. Room 6 starts at the Collector entrance. The six clears exercise recoil and overload. See the [ordered party controls](../F4/parties.csv) for every other arrangement.
- Solo runs use the weapon in the filename. Parties add a spear, Chakram and second bow to the first archer in that order.
- `last-sectors.inputs` has one row per weapon and opening. The first two fields identify the weapon and the compass direction. The remaining pairs give duration and input mask. Each scenario starts in phase three with one HP and seven plates. The selected weapon must finish the fight without a stomp.
- The separate Hammer test steps out of the first warning, boards the fist after the slam and verifies the rest and lift again after restoring a snapshot.

Run `dotnet test Tower.sln --filter FullyQualifiedName~ProductionEncounter`. See [Boss levels](../../../BOSSES.md#desktop-presentation-checks) for desktop rendering.
