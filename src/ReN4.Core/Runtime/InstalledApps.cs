namespace ReN4.Core.Runtime;

public sealed record InstalledApp(string Name, string BundleId);
public sealed record AppListSettings(bool Enabled);
public sealed record AppListResponse(bool Enabled, IReadOnlyList<InstalledApp> Apps);
