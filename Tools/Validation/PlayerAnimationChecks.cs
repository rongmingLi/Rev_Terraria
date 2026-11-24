using System;
using TerrariaMod.Player;

// Compile this file together with PlayerAnimationState.cs; no Unity runtime is needed.
// Expected poses come from PlayerFrame/CreateCompositeData in the archived native evidence.
internal static class PlayerAnimationChecks
{
    private static int _checks;

    private static int Main()
    {
        try
        {
            CheckWalking();
            CheckTransitions();
            CheckSwimming();
            CheckCompositePoses();
            CheckItemUseAndGravity();
            CheckCompositeArmStretchAndGravity();
            CheckWings();
            PlayerItemPoseChecks.Run();
            PlayerExpressionChecks.Run();
            Console.WriteLine($"PASS: {_checks} player animation behavior checks.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void CheckWalking()
    {
        var right = new PlayerAnimationState();
        var left = new PlayerAnimationState();
        right.Tick(3.75, false, false, false);
        Equal(19, right.LegFrame, "idle enters the native gait at frame 19");
        for (int tick = 1; tick <= 6001; tick++)
        {
            if (tick > 1) right.Tick(3.75, false, false, false);
            left.Tick(-3.75, false, false, false);
            Equal(right.LegFrame, left.LegFrame, $"facing-independent gait at tick {tick}");
            Require(right.LegFrame >= 7 && right.LegFrame <= 19, $"walk range at tick {tick}");
            if (tick == 6) Equal(19, right.LegFrame, "1.3 native counter has not crossed 8 after six ticks");
            if (tick == 7) Equal(7, right.LegFrame, "first counter crossing wraps 19 to 7");
            if (tick == 13) Equal(8, right.LegFrame, "counter residual survives the first crossing");
            if (tick == 30 || tick == 61 || tick == 601 || tick == 6001)
            {
                // Independent closed-form oracle for constant 1 px/tick, away from an exact threshold.
                decimal distanceCounter = tick * 1.3m;
                int crossings = (int)decimal.Floor(distanceCounter / 8m);
                int expected = crossings == 0 ? 19 : 7 + ((crossings - 1) % 13);
                Equal(expected, right.LegFrame, $"native constant-speed sample at tick {tick}");
            }
        }
        var slow = new PlayerAnimationState();
        for (int tick = 0; tick < 60; tick++) slow.Tick(0.0375, false, false, false);
        Equal(19, slow.LegFrame, "small nonzero movement remains a walking pose without a speed cutoff");
    }

    private static void CheckTransitions()
    {
        var state = new PlayerAnimationState();
        for (int tick = 0; tick < 13; tick++) state.Tick(3.75, false, false, false);
        state.Tick(0, false, false, false);
        Equal(0, state.LegFrame, "standing resets the legs");
        Equal(0, state.BodyFrame, "standing resets the body");
        state.Tick(3.75, false, false, false);
        Equal(19, state.LegFrame, "starting again restores the initial gait phase");
        for (int tick = 0; tick < 5; tick++) state.Tick(3.75, false, false, false);
        Equal(19, state.LegFrame, "stopping discarded the prior gait counter");
        state.Tick(3.75, true, false, false);
        Equal(5, state.LegFrame, "basic airborne legs use frame 5");
        Equal(5, state.BodyFrame, "basic airborne body follows the legs");
        state.Tick(0, false, false, false);
        Equal(0, state.LegFrame, "stationary landing returns to standing");
        state.Tick(3.75, true, false, false);
        state.Tick(3.75, false, false, false);
        Equal(19, state.LegFrame, "moving landing reenters the gait at frame 19");
        state.Tick(3.75, true, true, true);
        Equal(0, state.LegFrame, "mounted rider does not keep the airborne leg frame");
        state.Reset();
        Equal(0, state.LegFrame, "explicit reset clears the leg frame");
        Equal(0, state.SwimTime, "explicit reset clears the swim timer");
    }

    private static void CheckSwimming()
    {
        var state = new PlayerAnimationState();
        state.BeginSwim();
        Equal(30, state.SwimTime, "a swim stroke begins with 30 ticks");
        for (int tick = 1; tick <= 30; tick++)
        {
            state.Tick(0, true, true, false);
            int remaining = 30 - tick;
            Equal(remaining, state.SwimTime, $"swim countdown at tick {tick}");
            if (remaining > 0)
            {
                Require(state.LegFrame >= 7 && state.LegFrame <= 19, $"swim legs cycle at tick {tick}");
                Equal(remaining >= 11 && remaining <= 20 ? 5 : 0, state.BodyFrame,
                    $"swim body is independent of the legs at tick {tick}");
            }
            if (tick == 4) Equal(19, state.LegFrame, "swim counter equal to 8 does not advance");
            if (tick == 5) Equal(7, state.LegFrame, "swim counter above 8 advances");
            if (tick == 6)
            {
                state.BeginSwim();
                Equal(24, state.SwimTime, "an early stroke cannot restart the timer");
            }
        }
        Equal(5, state.LegFrame, "expired swim returns to the airborne pose");
        state.BeginSwim();
        for (int tick = 0; tick < 20; tick++) state.Tick(0, true, true, false);
        Equal(10, state.SwimTime, "stroke reaches the retrigger window");
        state.BeginSwim();
        Equal(30, state.SwimTime, "a late stroke restarts at 30 ticks");
        state.Tick(0, true, false, false);
        Equal(0, state.SwimTime, "leaving water immediately clears the stroke");
        Equal(5, state.LegFrame, "water exit restores the airborne legs");
        state.Tick(0, false, true, false);
        Equal(0, state.LegFrame, "being wet alone does not create a swim animation");
    }

    private static void CheckCompositePoses()
    {
        int[] columns = { 2, 3, 4, 5, 6, 2, 3, 4, 4, 4, 4, 3, 3, 3, 5, 6, 6, 5, 3, 3 };
        for (int body = 0; body < columns.Length; body++)
        {
            PlayerAnimationState.CompositeFrame(body, out int column, out int front, out int back);
            Equal(columns[body], column, $"composite arm column for body frame {body}");
            Equal(body < 5 ? 0 : 1, front, $"front arm row for body frame {body}");
            Equal(body < 5 ? 2 : 3, back, $"back arm row for body frame {body}");
        }
    }

    private static void CheckItemUseAndGravity()
    {
        Equal(1, PlayerAnimationState.SwingBodyFrame(0), "swing starts in body frame 1");
        Equal(1, PlayerAnimationState.SwingBodyFrame(0.333), "swing first native third");
        Equal(2, PlayerAnimationState.SwingBodyFrame(0.5), "swing middle native third");
        Equal(3, PlayerAnimationState.SwingBodyFrame(0.9), "swing last native third");
        Equal(3, PlayerAnimationState.SwingBodyFrame(1), "swing completes in body frame 3");
        Equal(3, PlayerAnimationState.ItemBodyFrame(2, 0.1, 19, 0), "drinking selects native body frame 3");
        Equal(3, PlayerAnimationState.ItemBodyFrame(3, 0.5, 19, 0), "thrusting selects native body frame 3");
        Equal(2, PlayerAnimationState.ItemBodyFrame(4, 0.5, 19, 0), "raised item selects native body frame 2");
        Equal(2, PlayerAnimationState.ItemBodyFrame(5, 0.5, 19, 60), "aiming up selects frame 2");
        Equal(3, PlayerAnimationState.ItemBodyFrame(5, 0.5, 19, 30), "aiming below the native 0.75-radian threshold stays horizontal");
        Equal(4, PlayerAnimationState.ItemBodyFrame(5, 0.5, 19, -60), "aiming down selects frame 4");
        Equal(2, PlayerAnimationState.ItemBodyFrame(13, 0.5, 19, 0), "use style 13 follows the three-stage native body cycle");
        Equal(0, PlayerAnimationState.ItemBodyFrame(8, 0.5, 19, 0), "use style 8 resets the body while the legs keep walking");
        Equal(19, PlayerAnimationState.ItemBodyFrame(10, 0.5, 19, 0), "use style 10 preserves the movement pose");
        Equal(3, PlayerAnimationState.ItemBodyFrame(7, 0.1, 19, 0), "use style 7 starts in frame 3");
        Equal(2, PlayerAnimationState.ItemBodyFrame(7, 0.8, 19, 0), "use style 7 ends in frame 2");
        Equal(4, PlayerAnimationState.ItemBodyFrame(11, 0.1, 19, 0), "use style 11 first phase");
        Equal(3, PlayerAnimationState.ItemBodyFrame(11, 0.7, 19, 0), "use style 11 middle phase");
        Equal(2, PlayerAnimationState.ItemBodyFrame(11, 0.9, 19, 0), "use style 11 final phase");
        foreach (double angle in new[] { -75.0, -20.0, 0.0, 25.0, 80.0 })
        {
            Equal(angle, PlayerAnimationState.LocalAimAngle(angle, 1), $"normal gravity aim {angle}");
            Equal(-angle, PlayerAnimationState.LocalAimAngle(angle, -1), $"inverted gravity aim {angle}");
        }
    }

    private static void CheckCompositeArmStretchAndGravity()
    {
        Equal(0, PlayerAnimationState.MapCompositeArmStretchToRow(PlayerAnimationState.CompositeArmStretch.Full), "stretch Full -> row 0");
        Equal(3, PlayerAnimationState.MapCompositeArmStretchToRow(PlayerAnimationState.CompositeArmStretch.None), "stretch None -> row 3");
        Equal(2, PlayerAnimationState.MapCompositeArmStretchToRow(PlayerAnimationState.CompositeArmStretch.Quarter), "stretch Quarter -> row 2");
        Equal(1, PlayerAnimationState.MapCompositeArmStretchToRow(PlayerAnimationState.CompositeArmStretch.ThreeQuarters), "stretch ThreeQuarters -> row 1");

        PlayerAnimationState.CreateCompositeArmData(true, PlayerAnimationState.CompositeArmStretch.Quarter, 45.0, 1, true, out int fCol, out int fRow, out double fAng);
        Equal(7, fCol, "composite front arm uses column 7");
        Equal(2, fRow, "composite front arm Quarter uses row 2");
        Equal(45.0, fAng, "composite front arm normal gravity angle");

        PlayerAnimationState.CreateCompositeArmData(true, PlayerAnimationState.CompositeArmStretch.ThreeQuarters, 45.0, -1, false, out int bCol, out int bRow, out double bAng);
        Equal(8, bCol, "composite back arm uses column 8");
        Equal(1, bRow, "composite back arm ThreeQuarters uses row 1");
        Equal(-45.0, bAng, "composite back arm inverted gravity angle negated");
    }

    private static void CheckWings()
    {
        var ordinary = new PlayerAnimationState();
        for (int tick = 1; tick <= 80; tick++)
        {
            ordinary.TickWings(1, true, true);
            Equal((tick / 5) % 4, ordinary.WingFrame, $"ordinary wing five-tick cadence at tick {tick}");
        }
        ordinary.TickWings(1, false, true);
        Equal(3, ordinary.WingFrame, "ordinary wings use frame 3 while airborne without flapping");
        ordinary.TickWings(1, false, false);
        Equal(0, ordinary.WingFrame, "ordinary wings fold to frame 0 on the ground");

        var sevenFrames = new PlayerAnimationState();
        for (int tick = 1; tick <= 56; tick++)
        {
            sevenFrames.TickWings(43, true, true);
            int advances = tick / 4;
            Equal(advances == 0 ? 0 : 1 + ((advances - 1) % 6), sevenFrames.WingFrame,
                $"slot 43 skips frame 0 when its seven-frame cycle wraps at tick {tick}");
        }

        var eightFrames = new PlayerAnimationState();
        for (int tick = 1; tick <= 48; tick++)
        {
            eightFrames.TickWings(48, true, true);
            Equal((tick / 3) % 8, eightFrames.WingFrame, $"slot 48 three-tick cadence at tick {tick}");
        }

        var changed = new PlayerAnimationState();
        for (int tick = 0; tick < 4; tick++) changed.TickWings(1, true, true);
        changed.TickWings(48, true, true);
        Equal(0, changed.WingFrame, "changing the wing slot discards the previous counter");
        changed.TickWings(48, true, true);
        Equal(0, changed.WingFrame, "new wing waits for its own third tick");
        changed.TickWings(48, true, true);
        Equal(1, changed.WingFrame, "new wing advances after a complete three-tick interval");
        changed.Reset();
        Equal(0, changed.WingFrame, "player animation reset clears the wing frame");
        changed.TickWings(1, true, true);
        Equal(0, changed.WingFrame, "player animation reset clears the wing counter");
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        _checks++;
        if (!Equals(expected, actual)) throw new InvalidOperationException($"FAIL: {label}: expected {expected}, got {actual}.");
    }

    private static void Require(bool condition, string label)
    {
        _checks++;
        if (!condition) throw new InvalidOperationException("FAIL: " + label);
    }
}
