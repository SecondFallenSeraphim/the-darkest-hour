using Robust.Shared.Configuration;

namespace Content.Shared._DarkestHour.CCVar;

[CVarDefs]
public sealed class DHCVars
{
    /// <summary>
    /// Сколько нижних Z-уровней клиент рисует сквозь проёмы (не больше 3; 0 — не рисовать, глубже — дымка). Для слабых ПК.
    /// </summary>
    public static readonly CVarDef<int> ZLevelsRenderDepth =
        CVarDef.Create("dh.zlevels_render_depth", 3, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Сколько нижних Z-уровней сервер присылает игроку сквозь проёмы (зонды видимости).</summary>
    public static readonly CVarDef<int> ZLevelsProbeDepth =
        CVarDef.Create("dh.zlevels_probe_depth", 3, CVar.SERVERONLY);

    /// <summary>Реплики над персонажем появляются посимвольно (терминальная строка, решение автора 2026-11-11).</summary>
    public static readonly CVarDef<bool> SpeechTypewriter =
        CVarDef.Create("dh.speech_typewriter", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Строки развёртки поверх окон (общий стиль TDH, выбор автора 2026-11-11).</summary>
    public static readonly CVarDef<bool> UiScanlines =
        CVarDef.Create("dh.ui_scanlines", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Надписи окон — моноширинным шрифтом (общий стиль TDH).</summary>
    public static readonly CVarDef<bool> UiMonoWindows =
        CVarDef.Create("dh.ui_mono_windows", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Голосования за режим и карту запускаются сами при входе в лобби (план осады п. 23, решение автора 2026-11-18),
    /// если есть из чего выбирать (больше одного режима в голосовании / больше одной подходящей карты).
    /// </summary>
    public static readonly CVarDef<bool> LobbyAutoVote =
        CVarDef.Create("dh.lobby_auto_vote", true, CVar.SERVERONLY);

    /// <summary>Через сколько секунд после открытия лобби запускать эти голосования (чтобы игроки успели зайти).</summary>
    public static readonly CVarDef<float> LobbyAutoVoteDelay =
        CVarDef.Create("dh.lobby_auto_vote_delay", 20f, CVar.SERVERONLY);

    /// <summary>
    /// Soft dark character rim (shader polish). Off disables the rim post-shader only;
    /// AO / indoor falloff / space grain stay as their own paths.
    /// </summary>
    public static readonly CVarDef<bool> SoftCharacterRim =
        CVarDef.Create("dh.soft_character_rim", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Slight film grain in open space / rift only (never hangar or ground ops).</summary>
    public static readonly CVarDef<bool> SpaceFilmGrain =
        CVarDef.Create("dh.space_film_grain", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Full-screen midtone clarity grade (Clarity look). Off leaves AO/rim/lights/grain alone.
    /// </summary>
    public static readonly CVarDef<bool> WorldGrade =
        CVarDef.Create("dh.world_grade", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>World-grade contrast multiplier. Clarity default 1.08.</summary>
    public static readonly CVarDef<float> WorldGradeContrast =
        CVarDef.Create("dh.world_grade_contrast", 1.08f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Lift muddy midtones without blowing highlights. Clarity default 0.035.</summary>
    public static readonly CVarDef<float> WorldGradeMidLift =
        CVarDef.Create("dh.world_grade_mid_lift", 0.035f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Soft black crush toward Void Black. Clarity default 0.02.</summary>
    public static readonly CVarDef<float> WorldGradeBlackPoint =
        CVarDef.Create("dh.world_grade_black_point", 0.02f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Existing Hybrisa rain at the 64 look, plus fog, clouds and wet surfaces.
    /// Off restores the previous weather sprites. Does not change weather hazards, roofs or FOV.
    /// </summary>
    public static readonly CVarDef<bool> WeatherFx =
        CVarDef.Create("dh.weather_fx", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Unused rain density leftover; rain now uses the existing Hybrisa sprite.</summary>
    public static readonly CVarDef<float> WeatherFxRain =
        CVarDef.Create("dh.weather_fx_rain", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Fog density multiplier for the decorative weather overlay.</summary>
    public static readonly CVarDef<float> WeatherFxFog =
        CVarDef.Create("dh.weather_fx_fog", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// После Preset/Map в лобби запускать голосование за конфликт Вальдена (VAL-18-E / VAL-7-B / VAL-24-2f),
    /// если выбран режим Осады (siege total overhaul §8 / §13).
    /// </summary>
    public static readonly CVarDef<bool> WaldenConflictVote =
        CVarDef.Create("dh.walden_conflict_vote", true, CVar.SERVERONLY);

    /// <summary>
    /// Длительность голосования за конфликт Вальдена (секунды).
    /// Default 30s — short enough to decide before lobby stalls; Hide/Show keeps the map usable.
    /// </summary>
    public static readonly CVarDef<float> WaldenConflictVoteTimer =
        CVarDef.Create("dh.walden_conflict_vote_timer", 30f, CVar.SERVERONLY);
}
