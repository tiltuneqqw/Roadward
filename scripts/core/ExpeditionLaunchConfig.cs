namespace LetTheDeadManTalk.Core;

public sealed record ExpeditionLaunchData(
    int MapLevel,
    string DifficultyName,
    float Difficulty,
    float RewardMultiplier,
    string BiomeId = ""
);

public static class ExpeditionLaunchConfig
{
    public static ExpeditionLaunchData? PendingExpedition { get; private set; }

    public static void SetPending(ExpeditionLaunchData data)
    {
        PendingExpedition = data;
    }

    public static ExpeditionLaunchData? ConsumePending()
    {
        ExpeditionLaunchData? data = PendingExpedition;
        PendingExpedition = null;
        return data;
    }

    public static void Clear()
    {
        PendingExpedition = null;
    }
}
