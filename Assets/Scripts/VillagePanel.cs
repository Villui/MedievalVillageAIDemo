using UnityEngine;

// Shared IMGUI frame for conversations and inventory.
internal static class VillagePanel
{
    internal static readonly Color Gold = new(.96f,.76f,.42f);
    internal static readonly Color Ink = new(.068f,.061f,.063f,.97f);
    internal static readonly Color Border = new(.44f,.34f,.23f);
    internal static readonly Color Paper = new(1,.95f,.84f);

    internal static void Fill(Rect rect, Color tint) =>
        GUI.DrawTexture(rect,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,tint,0,5);

    internal static void Draw(Rect rect)
    {
        Fill(rect, Gold);
        Fill(new Rect(rect.x+2, rect.y+2, rect.width-4, rect.height-4), Ink);
    }

    internal static void DrawLabel(GUIStyle style, GUIContent content, Rect rect, string value, int size, Color tint)
    {
        style.fontSize = size;
        style.normal.textColor = tint;
        content.text = value;
        style.Draw(rect, content, false, false, false, false);
    }
}
