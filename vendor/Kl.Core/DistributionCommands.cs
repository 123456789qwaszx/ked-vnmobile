namespace Kl.Core;

// ked-presentation-runtime v0.6.0 · StageCommandBridge.BuildTable에 등록된 앵커 명령.
// 독립 Player나 다른 버전에 이 목록을 적용하지 않는다.
internal static class DistributionCommands
{
    private static readonly HashSet<string> Player060 = new(StringComparer.Ordinal)
    {
        "pause", "actor", "slot", "cast", "pose", "face",
        "face_swap", "mirror", "rotate_by", "move_reset", "rotate_reset", "motion",
        "emoji", "emoji_off", "shot_zoom", "shot_pan", "shot_focus", "shot_track",
        "shot_dolly", "shot_roll", "shot_reset", "shot_reset_all", "shot_shake", "place",
        "left", "right", "up", "down", "focus_move", "focus_rotate",
        "focus_scale", "focus_reset", "depth", "fade_in", "fade_out", "fade",
        "char_move_to", "char_scale_to", "char_rotate_to", "char_visual", "char_visual_focus", "char_visual_defocus",
        "char_visual_dim", "char_visual_silhouette", "char_visual_inner_rim", "char_visual_outer_rim", "char_visual_clear", "bg_spawn",
        "bg_sprite", "bg_fade_in", "bg_fade_out", "bg_move", "bg_scale", "stage_mask",
        "stage_mask_reset", "insert_open", "insert_close", "cutin_open", "cutin_close", "cutin_panel",
        "bigcard_open", "bigcard_close", "popup", "popup_close", "bgm", "stop_bgm",
        "sfx", "stop_all_sfx", "voice", "stop_voice", "screen_cover", "screen_cover_clear",
        "screen_bars", "screen_bars_clear", "portrait", "portrait_close", "screen_flash", "screen_flash_clear",
        "screen_vignette", "screen_vignette_clear", "screen_noise", "screen_noise_clear", "stage_dim", "stage_dim_reset",
        "dim",
    };

    internal static string? Check(PlayerTemplate player, IReadOnlySet<string> commands)
    {
        if (commands.Count == 0) return null;
        if (player is not { Id: PlayerTemplate.BuiltIn, Version: "0.6.0" })
            return "이 Player의 명령 목록은 확인하지 못했습니다. 실제 재생 결과를 확인하세요.";
        var missing = commands.Except(Player060).Order(StringComparer.Ordinal).ToArray();
        if (missing.Length > 0)
            throw new InvalidDataException("Player 0.6.0에서 지원하지 않는 앵커 명령 · " + string.Join(", ", missing));
        return null;
    }
}
