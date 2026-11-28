namespace Tsundoku.Services;

/// <summary>Outcome of a cover re-render pass.</summary>
/// <param name="Updated">Covers downloaded again and saved at the current resolution.</param>
/// <param name="Failed">Covers whose source couldn't be found or downloaded; their existing file is kept.</param>
/// <param name="SkippedCustom">Custom covers the user chose themselves, left untouched.</param>
/// <param name="Completed">Whether the pending flag was cleared. False when every download failed, so it's retried next launch.</param>
public sealed record CoverRerenderResult(int Updated, int Failed, int SkippedCustom, bool Completed);
