namespace T2TOnline.Core.Lobby;

/// <summary>
/// What the native lobby needs that the game already has a word for: the need, and the game's own term. Screens put these
/// on cloned labels (<c>Localize.SetTerm</c>), so they read as the game does in all 15 languages, and no game text is copied
/// here. <c>tools/checks/lobbywords_check.py</c> checks each still exists in the game's source. "Quick Game" is the
/// game's word, never "Quick Play". Each stays on one line: that tool reads them by line.
/// </summary>
public static class LobbyTerms
{
    /// <summary>Start.</summary>
    public const string Start = "general/start";

    /// <summary>Back.</summary>
    public const string Back = "general/back";

    /// <summary>Ready!, the word on the game's own ready banner.</summary>
    public const string Ready = "v2ui/controller_assignment/player_ready";

    /// <summary>{0}/{1} Players, a formatted count for a header.</summary>
    public const string PlayersOf = "v2/ui/controller_assignment/player_count";

    /// <summary>{0}/{1}, the controller screen's own count in its team boxes: the lobby's ready count, after the game's ready tick.</summary>
    public const string CountOf = "v2ui/controller_assignment/player_count";

    /// <summary>{0}v{1}: the Quick Game rules page's skater count, its list's own label (the game's <c>ConvertSkaterCountToLocalizedString</c>; ja {0}対{1}).</summary>
    public const string SkaterCount = "v2/ui/game_settings/skater_count/label";

    /// <summary>Game Mode, the mode selector's label.</summary>
    public const string GameMode = "v2ui/choose_meta/game_mode";

    /// <summary>Campaign, a mode.</summary>
    public const string Campaign = "v2ui/title_screen/campaign";

    /// <summary>Quick Game, a mode.</summary>
    public const string QuickGame = "v2ui/title_screen/quick_match";

    /// <summary>New Run: Start's word on an empty slot, and the second prompt on a used one.</summary>
    public const string NewRun = "v2ui/title_screen/new_run";

    /// <summary>Continue Run: Start's word on a used slot.</summary>
    public const string ContinueRun = "v2ui/title_screen/continue_run";

    /// <summary>Act {0}.</summary>
    public const string ActN = "v2ui/run_end/act";

    /// <summary>Select.</summary>
    public const string Select = "navbar/select";

    /// <summary>Cancel: the countdown's and the Wait's B.</summary>
    public const string Cancel = "general/cancel";

    /// <summary>Close: the close prompt's answer.</summary>
    public const string Close = "general/close";

    /// <summary>Ok: a failure's only button.</summary>
    public const string Ok = "general/ok";

    /// <summary>Settings: a player's own settings from the lobby.</summary>
    public const string Settings = "general/settings";

    /// <summary>Loading..., a seat's state.</summary>
    public const string Loading = "ui/loading_screen/title";

    /// <summary>Auto: Play Online With's first choice (the game's Controller Icon Type row's own word).</summary>
    public const string Auto = "settings/graphics/controller/auto";

    /// <summary>Not Now: the offer's safe answer (blank in Italian in the game's own source, where the game falls back).</summary>
    public const string NotNow = "general/not_now";

    /// <summary>Quit: the saves-restored prompt's answer that closes the game (the game's own quit word, as on its quit prompt).</summary>
    public const string Quit = "general/quit";

    /// <summary>Controller, a device.</summary>
    public const string Controller = "settings/controls/gamepad";

    /// <summary>Keyboard, a device.</summary>
    public const string Keyboard = "settings/controls/keyboard";

    // The text panel's titles (MenuPanelText): each host screen by the name the game gives it (its header's term where it has one).

    /// <summary>Event: the event screen (the glossary's word; blank in Italian, where the panel says it in English).</summary>
    public const string PanelEvent = "glossary/event/title";

    /// <summary>Canadian Tariff: the Canada curse screen's own header (blank in Italian).</summary>
    public const string PanelCanada = "v2ui/canada_curse/title";

    /// <summary>Select a Superstar: the old squad screen picking its superstar.</summary>
    public const string PanelSuperstar = "old_squad/select_superstar";

    /// <summary>Build your Squad!: the old squad screen drafting the whole squad.</summary>
    public const string PanelDraft = "old_squad/intro";

    /// <summary>Squad: the old squad screen otherwise (blank in Italian).</summary>
    public const string PanelSquad = "glossary/squad/title";

    /// <summary>Skater Selection: the benchwarmers screen's own title.</summary>
    public const string PanelBenchwarmers = "benchwarmers/title";

    /// <summary>Controller Assignment: the controller screen's own title.</summary>
    public const string PanelControllers = "v2ui/controller_assignment/title";

    /// <summary>Pause Menu: the map's menu header and the match's pause tab.</summary>
    public const string PanelPause = "v2/ui/pause_menu/tab/pause";

    /// <summary>Lineup: the lineup screen (its pause menu button's word).</summary>
    public const string PanelLineup = "ingame/menu/buttons/see_lineup";

    /// <summary>Intermission: the match's menu between periods (blank in Italian).</summary>
    public const string PanelIntermission = "glossary/intermission/title";

    /// <summary>Run Stats: the run-end screen during a run, and at its end.</summary>
    public const string PanelRunStats = "v2ui/run_end/during_run_title";

    /// <summary>History: the run history from the title.</summary>
    public const string PanelHistory = "v2ui/title_screen/history";

    /// <summary>Permanent Unlock: the new-unlocks screen's own header.</summary>
    public const string PanelPermanentUnlock = "v2ui/permanent_unlock/title";

    /// <summary>Select Relic: the relic reward screen's own header.</summary>
    public const string PanelSelectRelic = "v2ui/relic_reward/select_relic";

    /// <summary>Select Power-up: the power-up reward screen's own header.</summary>
    public const string PanelSelectPowerUp = "v2/ui/skater_powerup_reward/select_powerup";

    /// <summary>Choose Your Squad: the squad choice screen's own title.</summary>
    public const string PanelChooseSquad = "v2ui/choose_meta/title";

    /// <summary>Game Settings: the match settings screen's own title.</summary>
    public const string PanelGameSettings = "v2/ui/game_settings/title";

    /// <summary>Unlockables: the unlockables screen's own header.</summary>
    public const string PanelUnlockables = "v2ui/unlock/title";

    /// <summary>Glossary: the glossary's own word (blank in Italian).</summary>
    public const string PanelGlossary = "glossary/title";

    /// <summary>Menu: any other host screen (a newer host's screen this game doesn't know; its name stays in the log).</summary>
    public const string PanelMenu = "v2ui/world_map/menu";

    /// <summary>Nurse: the Nurse's procedure screen when the host's names no procedure this game knows.</summary>
    public const string PanelNurse = "v2ui/world_map/node/nurse";

    /// <summary>{0} MORE: rows past the panel's room (the Nurse roster's own word; blank in Italian).</summary>
    public const string PanelMore = "v2ui/event_choice/nurse/roster/more";

    /// <summary>Skater: an event choice of a skater.</summary>
    public const string KindSkater = "v2ui/compendium/itemtype/player";

    /// <summary>Power-up: an event choice of a power-up.</summary>
    public const string KindPowerUp = "v2ui/permanent_unlock/powerup/popup_1";

    /// <summary>Relic: an event choice of a relic.</summary>
    public const string KindRelic = "v2ui/compendium/itemtype/relic";

    /// <summary>Talent: an event choice of a talent.</summary>
    public const string KindTalent = "v2ui/compendium/itemtype/talent";
}
