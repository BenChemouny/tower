namespace Tower.Simulation;

public interface IMovementWorld
{
    // X and Y are the proposed feet position in simulation units. Body dimensions
    // are in pixels, with zero selecting the configured actor dimensions.
    // Pass a dynamic tile index to exclude that tile during terrain-driven movement.
    bool BlocksActor(int previousY, int x, int y, bool drop, int height = 0, int width = 0, int ignoreTile = -1);

    // Moving-platform motion for the current action tick, in simulation units
    // per tick. Null means there is no moving platform underfoot.
    // X and Y are the actor's feet in simulation units. Width is in pixels.
    (int X, int Y)? GroundVelocity(int x, int y, int width);
}
