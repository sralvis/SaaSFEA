namespace SaaSFEA.Core.Model;

/// <summary>
/// Generates ASCE 7-22 Section 2.3.1 (LRFD) and Section 2.4.1 (ASD) load combinations
/// from a model's primary <see cref="LoadCase"/> definitions.
/// </summary>
public static class Asce722LoadCombinationGenerator
{
    /// <summary>
    /// Generates ASCE 7-22 LRFD and/or ASD load combinations for the supplied load cases.
    /// </summary>
    /// <param name="loadCases">Primary load cases in the model.</param>
    /// <param name="includeLrfd">Whether to generate ASCE 7-22 §2.3.1 LRFD combinations.</param>
    /// <param name="includeAsd">Whether to generate ASCE 7-22 §2.4.1 ASD combinations.</param>
    /// <param name="includeLateralReversals">Whether to include negative (<c>-</c>) sign reversals for Wind and Seismic load cases.</param>
    /// <returns>An ordered, deduplicated list of <see cref="LoadCombination"/> instances.</returns>
    public static IReadOnlyList<LoadCombination> Generate(
        IEnumerable<LoadCase> loadCases,
        bool includeLrfd = true,
        bool includeAsd = true,
        bool includeLateralReversals = true)
    {
        ArgumentNullException.ThrowIfNull(loadCases);

        List<LoadCase> cases = loadCases.ToList();
        if (cases.Count == 0)
        {
            return [];
        }

        List<LoadCase> dead = cases.Where(c => c.Category == LoadCaseCategory.Dead).ToList();
        List<LoadCase> live = cases.Where(c => c.Category == LoadCaseCategory.Live).ToList();
        List<LoadCase> roofLive = cases.Where(c => c.Category == LoadCaseCategory.RoofLive).ToList();
        List<LoadCase> snow = cases.Where(c => c.Category == LoadCaseCategory.Snow).ToList();
        List<LoadCase> wind = cases.Where(c => c.Category == LoadCaseCategory.Wind).ToList();
        List<LoadCase> seismic = cases.Where(c => c.Category == LoadCaseCategory.Seismic).ToList();
        List<LoadCase> thermal = cases.Where(c => c.Category == LoadCaseCategory.Thermal).ToList();

        var results = new List<LoadCombination>();
        var seenSignatures = new HashSet<string>(StringComparer.Ordinal);
        int lrfdIndex = 1;
        int asdIndex = 1;

        void TryAdd(LoadCombinationType type, string name, List<LoadCaseFactor> factors)
        {
            List<LoadCaseFactor> nonZero = factors
                .Where(f => Math.Abs(f.Factor) > 1e-12)
                .ToList();

            if (nonZero.Count == 0)
            {
                return;
            }

            string signature = $"{(int)type}:" + string.Join(
                "|",
                nonZero.OrderBy(f => f.LoadCaseId, StringComparer.Ordinal)
                       .Select(f => $"{f.LoadCaseId}={f.Factor:G6}"));

            if (!seenSignatures.Add(signature))
            {
                return;
            }

            string id = type == LoadCombinationType.Lrfd
                ? $"LRFD-{lrfdIndex++:D2}"
                : $"ASD-{asdIndex++:D2}";

            results.Add(new LoadCombination(id, name, type, nonZero));
        }

        // Helper to build gravity companion list for (Lr or S)
        List<(string Label, List<LoadCase> Cases)> roofOrSnowOptions = BuildRoofOrSnowOptions(roofLive, snow);
        double[] lateralSigns = includeLateralReversals ? [1.0, -1.0] : [1.0];

        if (includeLrfd)
        {
            // LRFD 1: 1.4D
            if (dead.Count > 0)
            {
                TryAdd(LoadCombinationType.Lrfd, "LRFD 1: 1.4D", Factors(dead, 1.4));
            }

            // LRFD 2: 1.2D + 1.6L + 0.5(Lr or S)
            foreach ((string label, List<LoadCase> rsCases) in roofOrSnowOptions)
            {
                var f = new List<LoadCaseFactor>();
                f.AddRange(Factors(dead, 1.2));
                f.AddRange(Factors(live, 1.6));
                f.AddRange(Factors(rsCases, 0.5));
                string name = rsCases.Count > 0
                    ? $"LRFD 2: 1.2D + 1.6L + 0.5{label}"
                    : "LRFD 2: 1.2D + 1.6L";
                TryAdd(LoadCombinationType.Lrfd, name, f);
            }

            // LRFD 3: 1.2D + 1.6(Lr or S) + (1.0L or 0.5W)
            if (roofLive.Count > 0 || snow.Count > 0)
            {
                foreach ((string label, List<LoadCase> rsCases) in roofOrSnowOptions.Where(o => o.Cases.Count > 0))
                {
                    var fLive = new List<LoadCaseFactor>();
                    fLive.AddRange(Factors(dead, 1.2));
                    fLive.AddRange(Factors(rsCases, 1.6));
                    fLive.AddRange(Factors(live, 1.0));
                    TryAdd(LoadCombinationType.Lrfd, $"LRFD 3a: 1.2D + 1.6{label} + 1.0L", fLive);

                    foreach (LoadCase w in wind)
                    {
                        foreach (double sign in lateralSigns)
                        {
                            var fWind = new List<LoadCaseFactor>();
                            fWind.AddRange(Factors(dead, 1.2));
                            fWind.AddRange(Factors(rsCases, 1.6));
                            fWind.Add(new LoadCaseFactor(w.Id, 0.5 * sign));
                            string signStr = sign > 0 ? "+" : "-";
                            TryAdd(LoadCombinationType.Lrfd, $"LRFD 3b: 1.2D + 1.6{label} {signStr} 0.5{w.Name}", fWind);
                        }
                    }
                }
            }

            // LRFD 4: 1.2D + 1.0W + 1.0L + 0.5(Lr or S)
            foreach (LoadCase w in wind)
            {
                foreach (double sign in lateralSigns)
                {
                    foreach ((string label, List<LoadCase> rsCases) in roofOrSnowOptions)
                    {
                        var f = new List<LoadCaseFactor>();
                        f.AddRange(Factors(dead, 1.2));
                        f.Add(new LoadCaseFactor(w.Id, 1.0 * sign));
                        f.AddRange(Factors(live, 1.0));
                        f.AddRange(Factors(rsCases, 0.5));
                        string signStr = sign > 0 ? "+" : "-";
                        string rsSuffix = rsCases.Count > 0 ? $" + 0.5{label}" : string.Empty;
                        TryAdd(LoadCombinationType.Lrfd, $"LRFD 4: 1.2D {signStr} 1.0{w.Name} + 1.0L{rsSuffix}", f);
                    }
                }
            }

            // LRFD 5: 0.9D + 1.0W
            foreach (LoadCase w in wind)
            {
                foreach (double sign in lateralSigns)
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 0.9));
                    f.Add(new LoadCaseFactor(w.Id, 1.0 * sign));
                    string signStr = sign > 0 ? "+" : "-";
                    TryAdd(LoadCombinationType.Lrfd, $"LRFD 5: 0.9D {signStr} 1.0{w.Name}", f);
                }
            }

            // LRFD 6: 1.2D + 1.0E + 1.0L + 0.2S
            foreach (LoadCase e in seismic)
            {
                foreach (double sign in lateralSigns)
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 1.2));
                    f.Add(new LoadCaseFactor(e.Id, 1.0 * sign));
                    f.AddRange(Factors(live, 1.0));
                    f.AddRange(Factors(snow, 0.2));
                    string signStr = sign > 0 ? "+" : "-";
                    string sSuffix = snow.Count > 0 ? " + 0.2S" : string.Empty;
                    TryAdd(LoadCombinationType.Lrfd, $"LRFD 6: 1.2D {signStr} 1.0{e.Name} + 1.0L{sSuffix}", f);
                }
            }

            // LRFD 7: 0.9D + 1.0E
            foreach (LoadCase e in seismic)
            {
                foreach (double sign in lateralSigns)
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 0.9));
                    f.Add(new LoadCaseFactor(e.Id, 1.0 * sign));
                    string signStr = sign > 0 ? "+" : "-";
                    TryAdd(LoadCombinationType.Lrfd, $"LRFD 7: 0.9D {signStr} 1.0{e.Name}", f);
                }
            }

            // LRFD Thermal (§2.3.4): 1.2D + 1.2T + 1.6L + 0.5(Lr or S) / 1.2D + 1.2T
            if (thermal.Count > 0)
            {
                var fThermal = new List<LoadCaseFactor>();
                fThermal.AddRange(Factors(dead, 1.2));
                fThermal.AddRange(Factors(thermal, 1.2));
                fThermal.AddRange(Factors(live, 1.6));
                if (roofLive.Count > 0)
                {
                    fThermal.AddRange(Factors(roofLive, 0.5));
                }
                else if (snow.Count > 0)
                {
                    fThermal.AddRange(Factors(snow, 0.5));
                }

                TryAdd(LoadCombinationType.Lrfd, "LRFD T: 1.2D + 1.2T + 1.6L", fThermal);
            }
        }

        if (includeAsd)
        {
            // ASD 1: 1.0D
            if (dead.Count > 0)
            {
                TryAdd(LoadCombinationType.Asd, "ASD 1: 1.0D", Factors(dead, 1.0));
            }

            // ASD 2: 1.0D + 1.0L
            if (live.Count > 0)
            {
                var f = new List<LoadCaseFactor>();
                f.AddRange(Factors(dead, 1.0));
                f.AddRange(Factors(live, 1.0));
                TryAdd(LoadCombinationType.Asd, "ASD 2: 1.0D + 1.0L", f);
            }

            // ASD 3: 1.0D + 1.0(Lr or S)
            foreach ((string label, List<LoadCase> rsCases) in roofOrSnowOptions.Where(o => o.Cases.Count > 0))
            {
                var f = new List<LoadCaseFactor>();
                f.AddRange(Factors(dead, 1.0));
                f.AddRange(Factors(rsCases, 1.0));
                TryAdd(LoadCombinationType.Asd, $"ASD 3: 1.0D + 1.0{label}", f);
            }

            // ASD 4: 1.0D + 0.75L + 0.75(Lr or S)
            if (live.Count > 0 && (roofLive.Count > 0 || snow.Count > 0))
            {
                foreach ((string label, List<LoadCase> rsCases) in roofOrSnowOptions.Where(o => o.Cases.Count > 0))
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 1.0));
                    f.AddRange(Factors(live, 0.75));
                    f.AddRange(Factors(rsCases, 0.75));
                    TryAdd(LoadCombinationType.Asd, $"ASD 4: 1.0D + 0.75L + 0.75{label}", f);
                }
            }

            // ASD 5: 1.0D + 0.6W
            foreach (LoadCase w in wind)
            {
                foreach (double sign in lateralSigns)
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 1.0));
                    f.Add(new LoadCaseFactor(w.Id, 0.6 * sign));
                    string signStr = sign > 0 ? "+" : "-";
                    TryAdd(LoadCombinationType.Asd, $"ASD 5: 1.0D {signStr} 0.6{w.Name}", f);
                }
            }

            // ASD 6a: 1.0D + 0.75L + 0.75(0.6W) + 0.75(Lr or S)
            foreach (LoadCase w in wind)
            {
                foreach (double sign in lateralSigns)
                {
                    foreach ((string label, List<LoadCase> rsCases) in roofOrSnowOptions)
                    {
                        var f = new List<LoadCaseFactor>();
                        f.AddRange(Factors(dead, 1.0));
                        f.AddRange(Factors(live, 0.75));
                        f.Add(new LoadCaseFactor(w.Id, 0.45 * sign));
                        f.AddRange(Factors(rsCases, 0.75));
                        string signStr = sign > 0 ? "+" : "-";
                        string rsSuffix = rsCases.Count > 0 ? $" + 0.75{label}" : string.Empty;
                        TryAdd(LoadCombinationType.Asd, $"ASD 6a: 1.0D + 0.75L {signStr} 0.45{w.Name}{rsSuffix}", f);
                    }
                }
            }

            // ASD 7: 0.6D + 0.6W
            foreach (LoadCase w in wind)
            {
                foreach (double sign in lateralSigns)
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 0.6));
                    f.Add(new LoadCaseFactor(w.Id, 0.6 * sign));
                    string signStr = sign > 0 ? "+" : "-";
                    TryAdd(LoadCombinationType.Asd, $"ASD 7: 0.6D {signStr} 0.6{w.Name}", f);
                }
            }

            // ASD 8: 1.0D + 0.7E
            foreach (LoadCase e in seismic)
            {
                foreach (double sign in lateralSigns)
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 1.0));
                    f.Add(new LoadCaseFactor(e.Id, 0.7 * sign));
                    string signStr = sign > 0 ? "+" : "-";
                    TryAdd(LoadCombinationType.Asd, $"ASD 8: 1.0D {signStr} 0.7{e.Name}", f);
                }
            }

            // ASD 9: 1.0D + 0.75L + 0.75(0.7E) + 0.75S
            foreach (LoadCase e in seismic)
            {
                foreach (double sign in lateralSigns)
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 1.0));
                    f.AddRange(Factors(live, 0.75));
                    f.Add(new LoadCaseFactor(e.Id, 0.525 * sign));
                    f.AddRange(Factors(snow, 0.75));
                    string signStr = sign > 0 ? "+" : "-";
                    string sSuffix = snow.Count > 0 ? " + 0.75S" : string.Empty;
                    TryAdd(LoadCombinationType.Asd, $"ASD 9: 1.0D + 0.75L {signStr} 0.525{e.Name}{sSuffix}", f);
                }
            }

            // ASD 10: 0.6D + 0.7E
            foreach (LoadCase e in seismic)
            {
                foreach (double sign in lateralSigns)
                {
                    var f = new List<LoadCaseFactor>();
                    f.AddRange(Factors(dead, 0.6));
                    f.Add(new LoadCaseFactor(e.Id, 0.7 * sign));
                    string signStr = sign > 0 ? "+" : "-";
                    TryAdd(LoadCombinationType.Asd, $"ASD 10: 0.6D {signStr} 0.7{e.Name}", f);
                }
            }

            // ASD Thermal
            if (thermal.Count > 0)
            {
                var fThermal = new List<LoadCaseFactor>();
                fThermal.AddRange(Factors(dead, 1.0));
                fThermal.AddRange(Factors(thermal, 1.0));
                TryAdd(LoadCombinationType.Asd, "ASD T: 1.0D + 1.0T", fThermal);
            }
        }

        return results;
    }

    private static List<(string Label, List<LoadCase> Cases)> BuildRoofOrSnowOptions(
        List<LoadCase> roofLive,
        List<LoadCase> snow)
    {
        var options = new List<(string Label, List<LoadCase> Cases)>();
        if (roofLive.Count > 0)
        {
            options.Add(("Lr", roofLive));
        }

        if (snow.Count > 0)
        {
            options.Add(("S", snow));
        }

        if (options.Count == 0)
        {
            options.Add((string.Empty, []));
        }

        return options;
    }

    private static List<LoadCaseFactor> Factors(IEnumerable<LoadCase> cases, double factor) =>
        cases.Select(c => new LoadCaseFactor(c.Id, factor)).ToList();
}
