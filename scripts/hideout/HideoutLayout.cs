using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Hideout;

public enum HideoutStationType
{
    TradeBoard,
    Forge,
    Stash,
    Expedition
}

public readonly record struct HideoutStationSpec(
    HideoutStationType Type,
    string DisplayName,
    string Subtitle,
    Vector3 Position,
    Vector3 StandPoint,
    float PadRadius,
    float RingRadius,
    float ClickRadius,
    float LabelHeight,
    Color AccentColor
);

public static class HideoutLayout
{
    // Matches default IsoCameraRig offset (17.9, 18.4, 17.9):
    // ScreenUp points away from camera (-X, -Z); ScreenRight points (+X, -Z).
    public static readonly Vector3 ScreenUp = new Vector3(-1.0f, 0.0f, -1.0f).Normalized();
    public static readonly Vector3 ScreenRight = new Vector3(1.0f, 0.0f, -1.0f).Normalized();

    public static readonly Vector3 CampfirePosition = Vector3.Zero;
    public const float CampfireColliderRadius = 1.10f;
    public const float HubClearRadius = 4.2f;

    public static Vector3 ScreenPoint(float right, float up, float y = 0.0f)
    {
        Vector3 p = ScreenRight * right + ScreenUp * up;
        return new Vector3(p.X, y, p.Z);
    }

    // Hero sits on the upper-left side of the campfire facing the flames (3/4 front toward welcome camera).
    public static Vector3 HeroSitPosition => ScreenPoint(-1.95f, 1.15f);

    // Cozy close-up framing for the Welcome Menu: campfire + sitting knight + forest & river behind.
    public static Vector3 WelcomeCameraPosition => ScreenPoint(1.55f, -7.85f, 3.85f);
    public static Vector3 WelcomeCameraLookTarget => ScreenPoint(-0.42f, 0.78f, 1.02f);
    public const float WelcomeCameraFov = 36.0f;

    // Expedition table faces between the player/campfire and the isometric camera.
    public static Vector3 ExpeditionPosition => ScreenPoint(10.0f, 1.5f);

    public static Vector3 ExpeditionTableForward
    {
        get
        {
            Vector3 toHub = CampfirePosition - ExpeditionPosition;
            toHub.Y = 0.0f;
            Vector3 toCamera = -ScreenUp;
            return (toHub.Normalized() * 0.58f + toCamera * 0.42f).Normalized();
        }
    }

    public static float ExpeditionTableYaw => System.MathF.Atan2(ExpeditionTableForward.X, ExpeditionTableForward.Z);
    public static Vector3 ExpeditionStandPoint => ExpeditionPosition + ExpeditionTableForward * 2.65f;

    // Original tilt & distance aligned to the table front (0 deg), then offset +20 deg.
    public static Vector3 ExpeditionCameraLookTarget => ExpeditionPosition + new Vector3(0.0f, 1.04f, 0.0f);
    public static Vector3 ExpeditionCameraPosition => ExpeditionCameraLookTarget + (ExpeditionTableForward * 2.616f + new Vector3(0.0f, 3.45f, 0.0f)).Rotated(Vector3.Up, Mathf.DegToRad(20.0f));
    public const float ExpeditionCameraFov = 34.0f;

    // Storytelling camp props off to the upper-right clearing edge, well clear of station paths.
    public static Vector3 TentPosition => ScreenPoint(3.9f, 5.7f);
    public static Vector3 WoodpilePosition => ScreenPoint(5.8f, 4.6f);

    public static IReadOnlyList<HideoutStationSpec> CreateStationSpecs()
    {
        return new[]
        {
            new HideoutStationSpec(
                Type: HideoutStationType.TradeBoard,
                DisplayName: "Trade Board",
                Subtitle: "Market & Orders",
                Position: ScreenPoint(-7.2f, 4.4f),
                StandPoint: ScreenPoint(-5.1f, 3.1f),
                PadRadius: 2.55f,
                RingRadius: 2.05f,
                ClickRadius: 2.35f,
                LabelHeight: 3.15f,
                AccentColor: Color.FromHtml("#F4C553")
            ),
            new HideoutStationSpec(
                Type: HideoutStationType.Forge,
                DisplayName: "Forge",
                Subtitle: "Craft & Upgrade",
                Position: ScreenPoint(-8.4f, -0.6f),
                StandPoint: ScreenPoint(-5.75f, -0.35f),
                PadRadius: 2.70f,
                RingRadius: 2.25f,
                ClickRadius: 2.55f,
                LabelHeight: 2.85f,
                AccentColor: Color.FromHtml("#FF7D3B")
            ),
            new HideoutStationSpec(
                Type: HideoutStationType.Stash,
                DisplayName: "Stash",
                Subtitle: "Item Storage",
                Position: ScreenPoint(-4.6f, -5.6f),
                StandPoint: ScreenPoint(-3.25f, -3.45f),
                PadRadius: 2.45f,
                RingRadius: 2.00f,
                ClickRadius: 2.35f,
                LabelHeight: 2.55f,
                AccentColor: Color.FromHtml("#E8BD4F")
            ),
            new HideoutStationSpec(
                Type: HideoutStationType.Expedition,
                DisplayName: "Expedition",
                Subtitle: "World Map",
                Position: ExpeditionPosition,
                StandPoint: ExpeditionStandPoint,
                PadRadius: 3.10f,
                RingRadius: 2.65f,
                ClickRadius: 2.95f,
                LabelHeight: 3.25f,
                AccentColor: Color.FromHtml("#4CE0F5")
            )
        };
    }

    public static List<RiverCrossing> CreateBackgroundRivers(BiomeRiverConfig riverCfg)
    {
        return new List<RiverCrossing>
        {
            new RiverCrossing(
                Center: ScreenPoint(0.0f, 12.6f),
                RoadDir: ScreenUp,
                FlowDir: ScreenRight,
                HalfWidth: Mathf.Max(2.55f, riverCfg.HalfWidth * 1.12f),
                BankWidth: Mathf.Max(1.75f, riverCfg.BankWidth * 1.10f),
                BridgeWidth: 0.0f,
                BridgeLength: 0.0f,
                MeanderPhase: 0.85f,
                MeanderAmp: 1.45f,
                IsCrossing: false,
                ArcAway: 0.0045f
            )
        };
    }
}
