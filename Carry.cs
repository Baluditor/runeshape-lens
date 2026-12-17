namespace RuneshapeLens;

internal record Carry(int Slot, string Name, string Effect)
{
    internal string Label => $"{Slot}  {Name}";
    internal string Detail => $"{Label} · {Effect}";
    internal string Explanation => Name switch
    {
        "Adaptive" => "Monsters take less damage from the element that hit them hardest.",
        "Arcane" => "Monsters gain energy shield and release a stunning nova when it runs out.",
        "Bloodletting" => "Monsters leech life, block life leech and apply Corrupted Blood.",
        "Bond" => "More rares can spawn with more modifiers. A dying rare can pass a modifier on.",
        "Celestial" => "A dying monster can explode for elemental damage.",
        "Cyclonic" => "Hits break armour, apply Wither and can inflict Exposure.",
        "Electrocuting" => "Monsters deal extra lightning damage, electrocute and leave shocked ground.",
        "Momentum" => "Monsters move faster and cannot slow below their base speed.",
        "Oath" => "A summoner can spawn and call in other monsters.",
        "Prismatic" => "Monsters resist elemental damage. Any damage can shock, chill or ignite.",
        "Protective" => "Monsters gain proximity shields at intervals.",
        "Soul" => "Union of Souls makes a packmate tougher and stronger when a monster dies.",
        "Stone" => "Monsters gain armour, a higher stun threshold and Earthly Prison.",
        "Tempest" => "All damage can shock and chill. Monsters resist both ailments.",
        "Time" => "A monster can come back at a higher rarity after it dies.",
        "Toxic" => "Hits can poison. Dying monsters can release toxic volatiles.",
        "Vision" => "Monsters reflect curses and can reflect shock or chill.",
        "Volcanic" => "Monsters gain extra fire damage and leave ignited ground. Any damage can ignite.",
        "Wisdom" => "Killing these monsters grants extra experience.",
        "Check rune" => "Check the reward name and stack size. Lens could not confirm the recipe.",
        _ => Effect
    };

    internal static Carry[] Resolve(Reading read, int[] slots)
    {
        var runes = Matcher.Recipe(read);
        bool known = slots.All(slot => slot > 0 && slot <= runes.Length);
        return slots.Select(slot => known ? Describe(slot, runes[slot - 1])
            : new Carry(slot, "Check rune", "Unconfirmed recipe")).ToArray();
    }

    // Recipes use the icon IDs for Rage and Volcanic. Show the in-game names.
    internal static Carry Describe(int slot, string rune)
    {
        string name = rune switch { "Enrage" => "Rage", "Gasp" => "Volcanic", _ => rune };
        string effect = name switch
        {
            "Adaptive" => "Elemental adaptation",
            "Arcane" => "Energy shield, stun nova",
            "Bloodletting" => "Leech, Corrupted Blood",
            "Bond" => "More rares and rare mods",
            "Celestial" => "Explosions on death",
            "Cold" => "Extra cold damage",
            "Cyclonic" => "Armour break, Wither",
            "Death" => "Slain monsters can merge",
            "Earth" => "Earthly spires",
            "Electrocuting" => "Electrocution, shock trails",
            "Fire" => "Extra fire damage",
            "Life" => "Shared life",
            "Lightning" => "Extra lightning damage",
            "Momentum" => "Speed, resists slows",
            "Moon" => "Moonbeams",
            "Oath" => "May summon allies",
            "Opulent" => "Higher monster rarity",
            "Power" => "Empowers runes",
            "Prismatic" => "Shock, chill, ignite, resists",
            "Protective" => "Proximity shields",
            "Rage" => "Periodic enrage",
            "Rebirth" => "Chance to revive",
            "Sky" => "Elemental tornadoes",
            "Soul" => "Union of Souls",
            "Stone" => "Armour, stun resist, prison",
            "Tempest" => "Shock and chill on hit",
            "Tidal" => "Tidal waves",
            "Time" => "Can return at higher rarity",
            "Toxic" => "Poison, toxic volatiles",
            "Vision" => "Reflects curses",
            "Volcanic" => "Fire damage, ignite trails",
            "Ward" => "Runic Ward",
            "Wisdom" => "Increased XP",
            _ => ""
        };
        return new(slot, name, effect);
    }
}
