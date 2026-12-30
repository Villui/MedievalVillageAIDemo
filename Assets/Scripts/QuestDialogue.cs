using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Quest conversations, read from Assets/Data/Resources/QuestDialogue.csv.
// Columns: conversation, speaker, text. Rows with the same conversation id are
// spoken in the order they appear. A speaker of Player is the player; anyone else is
// the other person, and either side may say several lines in a row.
internal static class QuestDialogue
{
    const string Resource = "QuestDialogue";
    static Dictionary<string, string[]> conversations;
    // For each loaded conversation, which of its lines the player says.
    static readonly Dictionary<string[], bool[]> speakers = new();

    // Reload Domain is off, so forget the last play session's copy of the file.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Forget()
    {
        conversations = null;
        speakers.Clear();
    }

    // False if this conversation did not come from the file.
    internal static bool TryGetSpeaker(string[] lines, int index, out bool player)
    {
        player = false;
        if (!speakers.TryGetValue(lines, out var said) || index >= said.Length) return false;
        player = said[index];
        return true;
    }

    // The same array comes back every time, so it can be compared by reference.
    internal static string[] Lines(string id)
    {
        conversations ??= Load();
        if (conversations.TryGetValue(id, out var lines)) return lines;
        Debug.LogError($"{Resource}.csv has no conversation called '{id}'.");
        return conversations[id] = new[] { "..." };
    }

    static Dictionary<string, string[]> Load()
    {
        var result = new Dictionary<string, string[]>();
        var file = Resources.Load<TextAsset>(Resource);
        if (!file)
        {
            Debug.LogError($"Could not load Resources/{Resource}.csv.");
            return result;
        }
        var lines = new Dictionary<string, List<string>>();
        var playerSays = new Dictionary<string, List<bool>>();
        var rows = Parse(file.text);
        for (int i = 1; i < rows.Count; i++) // Row 0 is the header.
        {
            var row = rows[i];
            if (row.Count == 1 && row[0].Length == 0) continue;
            if (row.Count != 3 || row[0].Length == 0 || row[2].Length == 0)
            {
                Debug.LogError($"{Resource}.csv row {i + 1} needs a conversation, a speaker and a text.", file);
                continue;
            }
            string id = row[0].Trim();
            if (!lines.TryGetValue(id, out var list))
            {
                lines[id] = list = new List<string>();
                playerSays[id] = new List<bool>();
            }
            list.Add(row[2]);
            playerSays[id].Add(row[1].Trim() == "Player");
        }
        foreach (var pair in lines)
        {
            var spoken = result[pair.Key] = pair.Value.ToArray();
            speakers[spoken] = playerSays[pair.Key].ToArray();
        }
        return result;
    }

    // Comma separated, with "quoted" fields that may hold commas, line breaks and "" quotes.
    static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"') field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n')
            {
                row.Add(field.ToString()); field.Clear();
                rows.Add(row); row = new List<string>();
            }
            else if (c != '\r') field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }
}