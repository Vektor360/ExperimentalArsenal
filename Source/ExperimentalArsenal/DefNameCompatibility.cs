using System;
using System.Collections.Generic;
using System.Reflection;
using System.Xml;
using Verse;

namespace ExperimentalArsenal
{
    [StaticConstructorOnStartup]
    public static class DefNameCompatibilityBootstrap
    {
        static DefNameCompatibilityBootstrap()
        {
            FieldInfo field = typeof(BackCompatibility).GetField(
                "conversionChain",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (!(field?.GetValue(null) is List<BackCompatibilityConverter> converters))
            {
                Log.Warning("[Experimental Arsenal] Could not register legacy def-name compatibility.");
                return;
            }

            if (!converters.Exists(converter => converter is BackCompatibilityConverter_ExperimentalArsenal))
            {
                int universalIndex = converters.FindIndex(converter =>
                    converter.GetType().Name == "BackCompatibilityConverter_Universal");
                converters.Insert(universalIndex >= 0 ? universalIndex : converters.Count,
                    new BackCompatibilityConverter_ExperimentalArsenal());
            }
        }
    }

    public sealed class BackCompatibilityConverter_ExperimentalArsenal : BackCompatibilityConverter
    {
        private static readonly Dictionary<string, string> LegacyDefNames =
            new Dictionary<string, string>
            {
                { "EA_Ammo_Perimeter25", "EA_Ammo_PerimeterGrenade" },
                { "EA_Ammo_Vector39", "EA_Ammo_VectorCartridge" },
                { "EA_Bullet_BurtonM1917", "EA_Bullet_Burton" },
                { "EA_Bullet_Ribeyrolles1918", "EA_Bullet_Ribeyrolles" },
                { "EA_Bullet_TKB059", "EA_Bullet_TKBTriple" },
                { "EA_Bullet_VillarPerosaM1915", "EA_Bullet_VillarPerosa" },
                { "EA_Gun_BurtonM1917", "EA_Gun_Burton" },
                { "EA_Gun_Perimeter25", "EA_Gun_Perimeter" },
                { "EA_Gun_Ribeyrolles1918", "EA_Gun_Ribeyrolles" },
                { "EA_Gun_TKB059", "EA_Gun_TKBTriple" },
                { "EA_Gun_Vector39", "EA_Gun_Vector" },
                { "EA_Gun_VillarPerosaM1915", "EA_Gun_VillarPerosa" },
                { "EA_ReloadPerimeter25", "EA_ReloadPerimeterWeapon" },
                { "EA_ReloadVector39", "EA_ReloadVectorWeapon" }
            };

        public override bool AppliesToVersion(int majorVer, int minorVer) => majorVer == 1 && minorVer <= 6;

        public override string BackCompatibleDefName(
            Type defType,
            string defName,
            bool forDefInjections,
            XmlNode node)
        {
            return LegacyDefNames.TryGetValue(defName, out string replacement) ? replacement : null;
        }

        public override Type GetBackCompatibleType(Type baseType, string providedClassName, XmlNode node) => null;

        public override void PostExposeData(object obj)
        {
        }
    }
}
