using UnityEngine;

// The game's text font: Assets/Fonts/Resources/GrenzeGotisch-Medium.ttf.
// UI Toolkit screens get it from their theme. OnGUI code sets GUI.skin.font = GameFont.Regular.
public static class GameFont
{
    static Font regular;
    public static Font Regular => regular ? regular : regular = Resources.Load<Font>("GrenzeGotisch-Medium");
}