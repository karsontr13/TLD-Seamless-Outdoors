namespace SeamlessOutdoors
{
    // Builds each of the mod's stateful objects on first use.
    internal static class ModServices
    {
        private static CapClipper s_CapClipper;
        internal static CapClipper CapClipper => s_CapClipper ?? (s_CapClipper = new CapClipper());

        private static CapShaper s_CapShaper;
        internal static CapShaper CapShaper => s_CapShaper ?? (s_CapShaper = new CapShaper());

        private static GroundBuildings s_GroundBuildings;
        internal static GroundBuildings GroundBuildings => s_GroundBuildings ?? (s_GroundBuildings = new GroundBuildings());

        private static GroundTerrains s_GroundTerrains;
        internal static GroundTerrains GroundTerrains => s_GroundTerrains ?? (s_GroundTerrains = new GroundTerrains());

        private static PlayerSnow s_PlayerSnow;
        internal static PlayerSnow PlayerSnow => s_PlayerSnow ?? (s_PlayerSnow = new PlayerSnow());

        private static GameHud s_GameHud;
        internal static GameHud GameHud => s_GameHud ?? (s_GameHud = new GameHud());

        private static SeasonAnnouncement s_SeasonAnnouncement;
        internal static SeasonAnnouncement SeasonAnnouncement => s_SeasonAnnouncement ?? (s_SeasonAnnouncement = new SeasonAnnouncement());

        private static SeasonIndicator s_SeasonIndicator;
        internal static SeasonIndicator SeasonIndicator => s_SeasonIndicator ?? (s_SeasonIndicator = new SeasonIndicator());

        private static TerrainDetail s_TerrainDetail;
        internal static TerrainDetail TerrainDetail => s_TerrainDetail ?? (s_TerrainDetail = new TerrainDetail());

        private static SnowAnimals s_SnowAnimals;
        internal static SnowAnimals SnowAnimals => s_SnowAnimals ?? (s_SnowAnimals = new SnowAnimals());

        private static SnowBench s_SnowBench;
        internal static SnowBench SnowBench => s_SnowBench ?? (s_SnowBench = new SnowBench());

        private static SnowCaps s_SnowCaps;
        internal static SnowCaps SnowCaps => s_SnowCaps ?? (s_SnowCaps = new SnowCaps());

        private static SnowClock s_SnowClock;
        internal static SnowClock SnowClock => s_SnowClock ?? (s_SnowClock = new SnowClock());

        private static SnowDeck s_SnowDeck;
        internal static SnowDeck SnowDeck => s_SnowDeck ?? (s_SnowDeck = new SnowDeck());

        private static SnowExport s_SnowExport;
        internal static SnowExport SnowExport => s_SnowExport ?? (s_SnowExport = new SnowExport());

        private static SnowFar s_SnowFar;
        internal static SnowFar SnowFar => s_SnowFar ?? (s_SnowFar = new SnowFar());

        private static SnowFine s_SnowFine;
        internal static SnowFine SnowFine => s_SnowFine ?? (s_SnowFine = new SnowFine());

        private static SnowFineState s_SnowFineState;
        internal static SnowFineState SnowFineState => s_SnowFineState ?? (s_SnowFineState = new SnowFineState());

        private static SnowGround s_SnowGround;
        internal static SnowGround SnowGround => s_SnowGround ?? (s_SnowGround = new SnowGround());

        private static SnowHardship s_SnowHardship;
        internal static SnowHardship SnowHardship => s_SnowHardship ?? (s_SnowHardship = new SnowHardship());

        private static SnowItems s_SnowItems;
        internal static SnowItems SnowItems => s_SnowItems ?? (s_SnowItems = new SnowItems());

        private static SnowMaterial s_SnowMaterial;
        internal static SnowMaterial SnowMaterial => s_SnowMaterial ?? (s_SnowMaterial = new SnowMaterial());

        private static SnowPlatform s_SnowPlatform;
        internal static SnowPlatform SnowPlatform => s_SnowPlatform ?? (s_SnowPlatform = new SnowPlatform());

        private static SnowRegionDepth s_SnowRegionDepth;
        internal static SnowRegionDepth SnowRegionDepth => s_SnowRegionDepth ?? (s_SnowRegionDepth = new SnowRegionDepth());

        private static SnowRoofs s_SnowRoofs;
        internal static SnowRoofs SnowRoofs => s_SnowRoofs ?? (s_SnowRoofs = new SnowRoofs());

        private static SnowSave s_SnowSave;
        internal static SnowSave SnowSave => s_SnowSave ?? (s_SnowSave = new SnowSave());

        private static SnowSeason s_SnowSeason;
        internal static SnowSeason SnowSeason => s_SnowSeason ?? (s_SnowSeason = new SnowSeason());

        private static SnowShape s_SnowShape;
        internal static SnowShape SnowShape => s_SnowShape ?? (s_SnowShape = new SnowShape());

        private static SnowShovel s_SnowShovel;
        internal static SnowShovel SnowShovel => s_SnowShovel ?? (s_SnowShovel = new SnowShovel());

        private static SnowState s_SnowState;
        internal static SnowState SnowState => s_SnowState ?? (s_SnowState = new SnowState());

        private static SnowVanilla s_SnowVanilla;
        internal static SnowVanilla SnowVanilla => s_SnowVanilla ?? (s_SnowVanilla = new SnowVanilla());

        private static SnowVehicles s_SnowVehicles;
        internal static SnowVehicles SnowVehicles => s_SnowVehicles ?? (s_SnowVehicles = new SnowVehicles());

        private static SnowWorld s_SnowWorld;
        internal static SnowWorld SnowWorld => s_SnowWorld ?? (s_SnowWorld = new SnowWorld());

        private static SnowshoePrints s_SnowshoePrints;
        internal static SnowshoePrints SnowshoePrints => s_SnowshoePrints ?? (s_SnowshoePrints = new SnowshoePrints());

        private static TrailDepth s_TrailDepth;
        internal static TrailDepth TrailDepth => s_TrailDepth ?? (s_TrailDepth = new TrailDepth());

        private static TrailWriter s_TrailWriter;
        internal static TrailWriter TrailWriter => s_TrailWriter ?? (s_TrailWriter = new TrailWriter());
    }
}
