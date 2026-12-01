using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace TerrariaMod.World
{
    public enum GenerationImplementation { Missing, Approximate, Recovered }
    public enum GenerationPassState { Completed, Disabled, NotImplemented }

    public sealed class GenerationPass
    {
        public string Id { get; }
        public string Name { get; }
        public bool Enabled { get; }
        public double Weight { get; }
        public GenerationImplementation Implementation { get; }
        private readonly Action<WorldGenerationContext> _apply;

        public GenerationPass(string id, string name, Action<WorldGenerationContext> apply = null,
            GenerationImplementation implementation = GenerationImplementation.Approximate,
            bool enabled = true, double weight = 1)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) throw new ArgumentException("Pass requires id and name.");
            if (weight <= 0 || double.IsNaN(weight) || double.IsInfinity(weight)) throw new ArgumentOutOfRangeException(nameof(weight));
            if (apply != null && implementation == GenerationImplementation.Missing) throw new ArgumentException("Missing pass cannot have an implementation.");
            Id = id; Name = name; Enabled = enabled; Weight = weight;
            Implementation = apply == null ? GenerationImplementation.Missing : implementation;
            _apply = apply;
        }

        internal void Apply(WorldGenerationContext context) => _apply(context);
    }

    public sealed class GenerationPassResult
    {
        public string Id { get; }
        public string Name { get; }
        public GenerationPassState State { get; }
        public GenerationImplementation Implementation { get; }
        public int? RandomCheck { get; }
        public long ElapsedMilliseconds { get; }

        internal GenerationPassResult(GenerationPass pass, GenerationPassState state, int? randomCheck, long elapsed)
        {
            Id = pass.Id; Name = pass.Name; State = state; Implementation = pass.Implementation;
            RandomCheck = randomCheck; ElapsedMilliseconds = elapsed;
        }
    }

    public sealed class WorldGenerationReport
    {
        private readonly List<GenerationPassResult> _passes = new List<GenerationPassResult>();
        public IReadOnlyList<GenerationPassResult> Passes => _passes.AsReadOnly();
        public int Seed { get; }
        public bool Completed { get; internal set; }
        public IReadOnlyList<bool> LiquidSettlementConvergence { get; internal set; } = Array.Empty<bool>();
        internal WorldGenerationReport(int seed) { Seed = seed; }
        internal void Add(GenerationPassResult result) => _passes.Add(result);
    }

    public static class WorldGenerationPipeline
    {
        public static WorldGenerationReport Run(WorldGenerationContext context,
            IReadOnlyList<GenerationPass> passes, Action<string, float> progress = null)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (passes == null) throw new ArgumentNullException(nameof(passes));
            var report = new WorldGenerationReport(context.Seed);
            double total = 0, completed = 0;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pass in passes)
            {
                if (pass == null || !ids.Add(pass.Id)) throw new ArgumentException("Duplicate or null generation pass.");
                if (pass.Enabled) total += pass.Weight;
            }
            context.GeneratingWorld = true;
            try
            {
                foreach (var pass in passes)
                {
                    if (!pass.Enabled)
                    {
                        report.Add(new GenerationPassResult(pass, GenerationPassState.Disabled, null, 0));
                        continue;
                    }
                    if (pass.Implementation == GenerationImplementation.Missing)
                    {
                        report.Add(new GenerationPassResult(pass, GenerationPassState.NotImplemented, null, 0));
                        completed += pass.Weight;
                        continue;
                    }
                    progress?.Invoke(pass.Name, total == 0 ? 0 : (float)(completed / total));
                    // RunPass 0x19b8878..0x19b88bc: each enabled pass starts from the same seed.
                    context.Random = new GenerationRandom(context.Seed);
                    var timer = Stopwatch.StartNew();
                    pass.Apply(context);
                    report.Add(new GenerationPassResult(pass, GenerationPassState.Completed, context.Random.Next(), timer.ElapsedMilliseconds));
                    completed += pass.Weight;
                }
                context.DungeonAccess?.KeepOpen(context.World);
                context.TempleEntrance?.Build(context.World);
                report.LiquidSettlementConvergence = context.LiquidSettlementConvergence.AsReadOnly();
                report.Completed = true;
                progress?.Invoke("世界生成完成", 1);
                return report;
            }
            finally
            {
                context.GeneratingWorld = false;
            }
        }
    }
}
