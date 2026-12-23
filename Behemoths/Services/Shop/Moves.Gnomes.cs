namespace Behemoths.Services.Shop
{
    internal static partial class Moves
    {
        private static void Gnomes()
        {
            Instead<EnemyGnome>("StateIdle", GnomeHeist.Drives);
            Instead<EnemyGnome>("StateMove", GnomeHeist.Drives);
            // Where a swing at the cart would otherwise send it looking for a player.
            Instead<EnemyGnome>("StateAttackMove", GnomeHeist.Drives);
            Instead<EnemyGnome>("RotationLogic", GnomeHeist.Faces);
        }
    }
}
