using OBK.Core.Localization;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;

namespace OBK.Core;

public sealed record GradeEstimation(bool Enabled = true, decimal Offset = 0.50m)
{
    public static GradeEstimation Disabled { get; } = new(false);
    public static decimal ParseOffset(string text)
    {
        if (!decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value))
            throw new ObkException(SharedStrings.ErrorGradeEstimation);
        new GradeEstimation(Offset: value).Validate();
        return value;
    }

    public void Validate()
    {
        if (Offset is < 0.01m or > 0.99m || Offset != decimal.Round(Offset, 2))
            throw new ObkException(SharedStrings.ErrorGradeEstimation);
    }
}

public sealed record GradeEstimationSettings
{
    public GradeEstimation Shared { get; init; } = new();
    public bool PerChild { get; init; }
    public Dictionary<string, GradeEstimation> Children { get; init; } = [];

    // Names can change and usernames can repeat across schools. Store no account text in preferences.
    public static string ChildKey(Login owner) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes($"{owner.Url.Length}:{owner.Url}{owner.Username}")));

    public GradeEstimation Resolve(Login owner)
    {
        var value = PerChild ? Child(owner) : Shared;
        return value with { Enabled = Shared.Enabled && value.Enabled };
    }
    public GradeEstimation Child(Login owner) => Children.GetValueOrDefault(ChildKey(owner)) ?? Shared;

    public GradeEstimationSettings WithPerChild(bool enabled, IEnumerable<Login> owners)
    {
        var children = new Dictionary<string, GradeEstimation>(Children);
        if (enabled)
            foreach (var owner in owners) children.TryAdd(ChildKey(owner), Shared);
        return this with { PerChild = enabled, Children = children };
    }

    public GradeEstimationSettings WithValue(Login? owner, GradeEstimation value)
    {
        value.Validate();
        if (owner is null) return this with { Shared = value };
        var children = new Dictionary<string, GradeEstimation>(Children) { [ChildKey(owner)] = value };
        return this with { Children = children };
    }

    public void Validate()
    {
        if (Shared is null || Children is null ||
            Children.Any(pair => pair.Key.Length != 64 || pair.Key.Any(c => !char.IsAsciiHexDigit(c)) || pair.Value is null))
            throw new ObkException(SharedStrings.ErrorGradeEstimation);
        Shared.Validate();
        foreach (var value in Children.Values) value.Validate();
    }
}
