namespace Ares.Common.Game.Loot;

/// <summary>
/// The loot container classes ARES does not serve yet. The game data lists every container class that decodes; a server
/// spawns and serves only the others.
/// </summary>
public static class LootContainerSupport
{
    /// <summary>Container classes ARES cannot serve yet, by class path, with what they need.</summary>
    public static IReadOnlyDictionary<string, string> Unsupported { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["/Game/Pioneer/Environment/Nature/Locations/Generic/Trees/ApricotTree_01/BP_SalvageContainer_Apricot.BP_SalvageContainer_Apricot_C"] = "acquisition method Dispenser; instant loot",
        ["/Game/Pioneer/Environment/Nature/Locations/Generic/Trees/LemonTree_01/BP_SalvageContainer_Lemon.BP_SalvageContainer_Lemon_C"] = "acquisition method Dispenser; instant loot",
        ["/Game/Pioneer/Environment/Nature/Locations/Generic/Trees/Olive_01/BP_SalvageContainer_Olive.BP_SalvageContainer_Olive_C"] = "acquisition method Dispenser; instant loot",
        ["/Game/Pioneer/Environment/Props/Commercial/Planters/BP_SalvageContainer_Shrub_03_H.BP_SalvageContainer_Shrub_03_H_C"] = "Blueprint graph (BeginPlay, construction script, event graph); root mesh with its own transform; acquisition method AutoFill; prompt on a proxy component; instant loot",
        ["/Game/Pioneer/Environment/Props/Dam/Planter_01/BP_SalvageContainer_Fertilizer.BP_SalvageContainer_Fertilizer_C"] = "Blueprint graph (BeginPlay, construction script, event graph); acquisition method AutoFill; prompt on a proxy component; instant loot",
        ["/Game/Pioneer/Environment/Props/Interactables/Android_01/BP_SocketContainer_Android_01_Lid_A.BP_SocketContainer_Android_01_Lid_A_C"] = "replicated construction-script component InteractQuestComponent",
        ["/Game/Pioneer/Environment/Props/Interactables/Android_01/BP_SocketContainer_Android_01_Lid_B.BP_SocketContainer_Android_01_Lid_B_C"] = "replicated construction-script component InteractQuestComponent",
        ["/Game/Pioneer/Environment/Props/Raider/AmmoBox_01/BP_SocketContainer_Raider_AmmoBox_01_Lid_A_Dynamic.BP_SocketContainer_Raider_AmmoBox_01_Lid_A_Dynamic_C"] = "replicated construction-script component Box",
        ["/Game/Pioneer/Environment/Props/Raider/AmmoBox_01/BP_SocketContainer_Raider_AmmoBox_01_Lid_A_DynamicHighTier.BP_SocketContainer_Raider_AmmoBox_01_Lid_A_DynamicHighTier_C"] = "replicated construction-script component Box",
        ["/Game/Pioneer/Environment/South/VolcanicRed/Meshes/Cliff_XL_01/BP_SalvageContainer_VolcanicRock_Temp.BP_SalvageContainer_VolcanicRock_Temp_C"] = "acquisition method AutoFill; instant loot",
    };

    /// <summary>Whether ARES serves the container class at <paramref name="classPath"/>.</summary>
    public static bool IsSupported(string classPath) => !Unsupported.ContainsKey(classPath);
}
