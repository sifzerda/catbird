namespace Catbird.Models.Editing;

public sealed record AudioEditHistoryEntry(string Description, AudioEditSnapshot Before, AudioEditSnapshot After, DateTimeOffset CreatedAt);