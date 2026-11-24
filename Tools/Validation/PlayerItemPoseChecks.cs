using System;
using TerrariaMod.Player;

internal static class PlayerItemPoseChecks
{
    public static void Run()
    {
        var start = PlayerItemPose.Swing(0, 40, 40, false, 0);
        Near(-6, start.X, "native overhead X");
        Near(32, start.Y, "native overhead Y from feet");
        Near(2.05, start.Rotation, "native overhead rotation");
        var middle = PlayerItemPose.Swing(0.5, 40, 40, false, 0);
        Near(2, middle.X, "native middle X");
        Near(32, middle.Y, "native middle Y from feet");
        Near(0.3, middle.Rotation, "native middle rotation");
        var end = PlayerItemPose.Swing(1, 40, 40, false, 0);
        Near(6, end.X, "native final X");
        Near(36, end.Y, "native final Y from feet");
        Near(-1.45, end.Rotation, "native final rotation");
        var adjusted = PlayerItemPose.Swing(0, 40, 40, true, 0);
        Near(start.X + 4, adjusted.X, "improved melee grip X");
        Near(start.Y + 2, adjusted.Y, "improved melee grip Y");
    }

    private static void Near(double expected, double actual, string message)
    {
        if (Math.Abs(expected - actual) > 0.00001)
            throw new Exception($"{message}: expected {expected}, got {actual}");
    }
}
