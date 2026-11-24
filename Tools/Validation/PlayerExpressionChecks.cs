using System;
using TerrariaMod.Player;

internal static class PlayerExpressionChecks
{
    public static void Run()
    {
        var eyes = new PlayerEyeState();
        for (int tick = 0; tick < 480; tick++)
        {
            eyes.Tick(false, false, false, false, false);
            int phase = tick % 240;
            int expected = phase < 234 ? 0 : phase < 236 || phase >= 238 ? 1 : 2;
            Require(eyes.Frame == expected, "normal blink tick " + tick);
        }
        eyes.BlinkOnHurt();
        for (int tick = 0; tick < 20; tick++)
        {
            eyes.Tick(false, false, false, false, false);
            Require(eyes.Frame == 2, "hurt blink tick " + tick);
        }
        eyes.Tick(false, false, false, false, false);
        Require(eyes.Frame == 0, "hurt blink returns to normal after 20 ticks");
        eyes.Reset();
        for (int tick = 0; tick < 121; tick++)
        {
            eyes.Tick(true, false, false, false, false);
            Require(eyes.Frame == (tick < 60 ? 0 : tick < 120 ? 1 : 2), "sleep eyelids tick " + tick);
        }
        eyes.Tick(false, false, false, false, false);
        Require(eyes.Frame == 0, "wake resets eyelids");
        for (int tick = 0; tick < 120; tick++)
        {
            eyes.Tick(false, true, false, false, false);
            Require(eyes.Frame == (tick < 100 ? 1 : 2), "low health eyelids tick " + tick);
        }
        eyes.BlinkOnHurt();
        eyes.Tick(false, false, true, false, false);
        Require(eyes.Frame == 2, "blindness closes eyes even during hurt blink");
        eyes.Tick(false, false, false, false, false);
        Require(eyes.Frame == 0, "blindness removal returns to normal");
        eyes.Reset();
        eyes.Tick(false, false, false, true, false);
        Require(eyes.Frame == 1, "tipsy starts half closed");
        eyes.Tick(false, false, false, false, true);
        Require(eyes.Frame == 1, "poison starts half closed");
        eyes.Reset();
        Require(eyes.Frame == 0, "reset returns open eyes");
        Console.WriteLine("PASS: original eyelid cycles, hurt, sleep, low-health and debuff transitions.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
    }
}
