namespace MVSepZinciri.Core;

/// <summary>MVSep'in döndürdüğü dosyalar arasından adım için doğru stem'i seçer.</summary>
public static class StemSelector
{
    private static readonly string[] ForbiddenVocalTokens =
        ["other", "noise", "instrumental", "instrum", "drums", "bass", "diğer", "enstrüman"];

    /// <summary>
    /// Sep_type 20: "Vocals"; 138: "Dry vocals"; 47: "Clean (dry)" / "Clean vocals".
    /// </summary>
    public static SeparationFile SelectVocals(IReadOnlyList<SeparationFile> files, int sepType)
    {
        if (files.Count == 0)
            throw ApiErrors.Protocol("MVSep hiç çıktı dosyası döndürmedi.", transient: true);

        string[] preferred = sepType switch
        {
            20 => ["vocals", "vocal"],
            138 => ["dry vocals", "vocals", "dry vocal", "clean (dry)"],
            47 => ["clean (dry)", "clean vocals", "dry", "clean", "vocals"],
            _ => ["vocals", "dry vocals", "clean (dry)", "clean vocals", "dry"],
        };

        // 1) Görünen tür adı birebir eşleşen dosya.
        foreach (var wanted in preferred)
        {
            var exact = files.FirstOrDefault(f => Normalize(f.Type) == wanted);
            if (exact != null) return exact;
        }

        // 2) Görünen tür adı istenen kelimeyi içeren dosya (ör. "Dry vocals (clean)").
        foreach (var wanted in preferred)
        {
            var partial = files.FirstOrDefault(f => Normalize(f.Type).Contains(wanted, StringComparison.Ordinal));
            if (partial != null && !IsForbidden(partial, sepType)) return partial;
        }

        // 3) Tek dosya döndüyse onu kullan.
        if (files.Count == 1) return files[0];

        // 4) Dosya adına bak.
        foreach (var wanted in preferred)
        {
            var byName = files.FirstOrDefault(f =>
                Path.GetFileNameWithoutExtension(f.Download).Contains(wanted.Replace(" ", "-"), StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileNameWithoutExtension(f.Download).Contains(wanted.Replace(" ", "_"), StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileNameWithoutExtension(f.Download).Contains(wanted.Replace(" ", ""), StringComparison.OrdinalIgnoreCase));
            if (byName != null && !IsForbidden(byName, sepType)) return byName;
        }

        // 5) Yasaklı olmayan ilk dosya.
        var fallback = files.FirstOrDefault(f => !IsForbidden(f, sepType));
        if (fallback != null) return fallback;

        var labels = string.Join(", ", files.Select(f => f.DisplayLabel));
        throw new MvsepApiException(
            ApiErrorKind.Protocol,
            $"Vokal çıktısı seçilemedi. MVSep'in döndürdüğü dosyalar: {labels}",
            $"no vocal stem among: {labels}", isTransient: false);
    }

    public static SeparationFile SelectInstrumental(IReadOnlyList<SeparationFile> files)
    {
        if (files.Count == 0)
            throw ApiErrors.Protocol("MVSep hiç çıktı dosyası döndürmedi.", transient: true);

        var exact = files.FirstOrDefault(f => Normalize(f.Type) == "instrumental" || Normalize(f.Type) == "instrum");
        if (exact != null) return exact;

        var byLabel = files.FirstOrDefault(f => Normalize(f.Type).Contains("instrumental", StringComparison.Ordinal));
        if (byLabel != null) return byLabel;

        var byName = files.FirstOrDefault(f =>
            Path.GetFileNameWithoutExtension(f.Download).Contains("instrumental", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileNameWithoutExtension(f.Download).Contains("instrum", StringComparison.OrdinalIgnoreCase));
        if (byName != null) return byName;

        var labels = string.Join(", ", files.Select(f => f.DisplayLabel));
        throw new MvsepApiException(
            ApiErrorKind.Protocol,
            $"Instrumental çıktısı bulunamadı. MVSep'in döndürdüğü dosyalar: {labels}",
            $"no instrumental stem among: {labels}", isTransient: false);
    }

    private static bool IsForbidden(SeparationFile file, int sepType)
    {
        var type = Normalize(file.Type);
        var name = Path.GetFileNameWithoutExtension(file.Download).ToLowerInvariant();
        // Sep_type 20'de "other" vokal değildir. Diğer modellerde "other" zaten tercih listesinde yok.
        return ForbiddenVocalTokens.Any(t => type == t || type.Contains(t, StringComparison.Ordinal) || name.EndsWith("_" + t) || name.EndsWith("-" + t));
    }

    private static string Normalize(string? value) =>
        (value ?? "").Trim().ToLowerInvariant().Replace("_", " ").Replace("-", " ");
}
