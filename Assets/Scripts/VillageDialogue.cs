using static VillagePanel;
using UnityEngine;
using UnityEngine.InputSystem;

internal sealed class VillageDialogue
{
    internal readonly MainQuest Quest = new();
    string[] conversation;
    VillageSpeaker speaker;
    internal string Prompt { get; set; }
    RenderTexture left, right;
    int line, visible;
    float elapsed;
    string displayed;
    const float LettersPerSecond = 32f;
    static string[] RideLines => QuestDialogue.Lines("cart_ride");
    float rideTime;
    bool automatic;
    // Both riders look over the same side of the cart, from opposite seats.
    internal void RideGlances(out float passenger, out float driver)
    {
        // Begin turning just before a cue and ease back only once the line ends.
        float t=rideTime-FirstCue;
        float hold=Mathf.SmoothStep(0,1,1+t/.45f)*
            Mathf.SmoothStep(0,1,1+(LineStart(RideLines.Length)-t)/.4f);
        float speaking=0;
        for(int i=0;i<RideLines.Length;i++)
        {
            if (Says(RideLines,i,false)) continue;
            speaking+=Mathf.SmoothStep(0,1,1+(t-LineStart(i))/.45f)*
                Mathf.SmoothStep(0,1,1+(LineStart(i+1)-t)/.45f);
        }
        passenger=-hold*48;
        driver=hold*speaking*58;
    }
    // Halvor speaks up a second before the quiet stretch ends. The cart stops about
    // RideWindow seconds later, so everything has to be said by then.
    const float FirstCue=VillageWagon.OpeningSeconds-1f, ReadPause=1.6f, RideWindow=19f;

    // Seconds after the first cue that a line begins. Each line stays up while it types
    // and then for a pause to read it, which shrinks if the script would overrun.
    static float LineStart(int index)
    {
        var lines = RideLines;
        float all = 0, before = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            float typing = lines[i].Length / LettersPerSecond;
            all += typing;
            if (i < index) before += typing;
        }
        float pause = Mathf.Clamp((RideWindow - all) / Mathf.Max(1, lines.Length), 0, ReadPause);
        return before + pause * index;
    }

    internal void DrawOpeningFade()
    {
        if (Event.current.type!=EventType.Repaint || rideTime>=VillageWagon.FadeSeconds) return;
        // Keep startup rendering and the two portrait captures behind solid black.
        const float warmup = .35f;
        float fade = Mathf.InverseLerp(warmup, VillageWagon.FadeSeconds, rideTime);
        float alpha=1-Mathf.SmoothStep(0,1,fade);
        var previous=GUI.color;
        GUI.color=new Color(0,0,0,alpha);
        GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
        GUI.color=previous;
    }
    string Current => automatic ? RideLines[line] : conversation[line];
    bool PlayerSpeaking => Says(automatic ? RideLines : conversation, line, !automatic);

    // Lines from the CSV name their speaker. Idle and trader lines, set on the
    // characters themselves, simply take turns.
    static bool Says(string[] lines, int index, bool playerStarts) =>
        QuestDialogue.TryGetSpeaker(lines, index, out bool player) ? player : index % 2 == (playerStarts ? 0 : 1);

    internal void Ride(Transform player, Transform driver, float yaw, float dt)
    {
        if (!driver) { Close(); return; }
        rideTime += dt;
        int cue = rideTime < FirstCue ? -1 : 0;
        while (cue >= 0 && cue < RideLines.Length && rideTime - FirstCue >= LineStart(cue + 1)) cue++;
        if (cue < 0)
        {
            // Bake one portrait per frame beneath the opening fade.
            if (rideTime > .05f && (!left || !right)) CapturePair(player, driver, yaw, true);
            return;
        }
        if (cue >= RideLines.Length)
        {
            if (automatic) Close();
            return;
        }
        if (!automatic)
        {
            automatic = true;
            CapturePair(player, driver, yaw);
        }
        if (line != cue || visible == 0)
        {
            line = cue;
            BeginLine();
        }
        TypeLine(dt);
    }
    bool Typing => visible < Current.Length;

    internal float FaceEachOther(Transform player, float yaw)
    {
        Vector3 direction = speaker.transform.position - player.position;
        direction.y = 0;
        if (direction.sqrMagnitude < .0001f) return yaw;
        float step = 280f * Time.deltaTime;
        if (!speaker.Seated)
            speaker.transform.rotation = Quaternion.RotateTowards(speaker.transform.rotation,
                Quaternion.LookRotation(-direction), step);
        return Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, step);
    }

    void BeginLine()
    {
        elapsed = 0;
        Reveal(Mathf.Min(1, Current.Length));
    }

    void Reveal(int count)
    {
        visible = count;
        // Keep the hidden suffix in the layout so centered words stay in place.
        displayed = Typing ? Current.Insert(count, "<color=#00000000>") + "</color>" : Current;
    }

    GUIStyle text;
    readonly GUIContent labelContent = new();
    internal bool Active => left != null && (automatic || speaker);



    internal void Close()
    {
        if (left) RenderTexture.ReleaseTemporary(left);
        if (right) RenderTexture.ReleaseTemporary(right);
        left = right = null;
        if (speaker) speaker.Listener=null;
        speaker = null;
        conversation = null;
        automatic = false;
        visible = 0;
        Prompt = null;
    }

    internal void Advance(Keyboard keys, Transform player)
    {
        if (!speaker || !speaker.isActiveAndEnabled ||
            (speaker.transform.position-player.position).sqrMagnitude > (speaker.Trader ? 16f : 9f) ||
            (keys != null && keys.escapeKey.wasPressedThisFrame))
        {
            Close();
            return;
        }
        if ((keys != null && (keys.eKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame))
            || Mouse.current?.leftButton.wasPressedThisFrame == true)
        {
            if (Typing) Reveal(Current.Length);
            else if (++line >= conversation.Length)
            {
                if (speaker.Trader)
                {
                    speaker.Introduced = true;
                    player.GetComponent<PlayerEquipment>().OpenShop(Quest);
                }
                else Quest.Finish(speaker, conversation);
                Close();
            }
            else BeginLine();
            return;
        }
        TypeLine(Time.unscaledDeltaTime);
    }

    void TypeLine(float dt)
    {
        if (!Typing) return;
        elapsed += dt;
        int count = Mathf.Min(Current.Length, 1 + Mathf.FloorToInt(elapsed * LettersPerSecond));
        if (count != visible) Reveal(count);
    }

    internal bool TryStart(Transform player, Keyboard keys, float yaw)
    {
        var nearby = VillageSpeaker.Nearby(player, yaw);
        if (!nearby) return false;
        if (keys == null || !keys.eKey.wasPressedThisFrame)
        {
            Prompt = nearby.Prompt;
            return false;
        }
        StartConversation(player,nearby,yaw);
        return true;
    }

    internal void StartConversation(Transform player, VillageSpeaker nearby, float yaw)
    {
        line = 0;
        speaker = nearby;
        conversation = Quest.Conversation(nearby);
        speaker.Listener=player;
        BeginLine();
        CapturePair(player, speaker.transform, yaw);
    }

    void CapturePair(Transform player, Transform partner, float yaw, bool warming = false)
    {
        try
        {
            if (!left)
            {
                left = VillagePortrait.Capture(player, yaw-player.eulerAngles.y+18);
                if (warming) return;
            }
            if (!right)
            {
                void Photograph() => right = VillagePortrait.Capture(partner,(automatic || warming) ? 40 : -18);
                // Astrid bends over the deer, which would leave her portrait looking at the ground.
                if (partner.TryGetComponent<IslandHuntress>(out var huntress)) huntress.WithHeadRaised(Photograph);
                else Photograph();
            }
        }
        catch
        {
            Close();
            throw;
        }
    }

    void Label(Rect rect,string value,int size,Color color) =>
        DrawLabel(text,labelContent,rect,value,size,color);

    static void Portrait(float x,Texture image,bool speaking)
    {
        Fill(new Rect(x,12,146,146),speaking ? Gold : Border);
        GUI.DrawTexture(new Rect(x+3,15,140,140),image,ScaleMode.StretchToFill,true,0,
            speaking ? Color.white : new Color(.67f,.67f,.67f),0,4);
    }

    internal void Draw(string notice = null)
    {
        Quest.Draw();
        if (Event.current.type != EventType.Repaint || (!Active && Prompt == null && notice == null)) return;
        text ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter,
            wordWrap = true, richText = true, font = GameFont.Regular };
        var old = GUI.matrix;
        float scale = Mathf.Min(Screen.width/980f,Screen.height/580f,1.65f);
        GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width*.5f-470*scale,Screen.height-204*scale,0),
            Quaternion.identity,new Vector3(scale,scale,1));
        if (notice != null && !Active)
        {
            Rect message = new(220, 86, 500, 36);
            Label(new Rect(message.x + 1, message.y + 2, message.width, message.height), notice, 20, Color.black);
            Label(message, notice, 20, Gold);
        }
        if (!Active && Prompt != null)
        {
            Rect box = new(310,124,320,44);
            Label(new Rect(box.x + 1,box.y + 2,box.width,box.height),Prompt,24,Color.black);
            Label(box,Prompt,24,Gold);
        }
        else if (automatic || speaker)
        {
            bool player = PlayerSpeaking;
            VillagePanel.Draw(new Rect(0,0,940,170));
            Portrait(13,left,player);
            Portrait(781,right,!player);
            Label(new Rect(174,3,592,39),player ? "You" : automatic ? VillageSpeaker.CoachName : speaker.Name,26,Gold);
            Label(new Rect(176,42,588,86),displayed,26,Paper);
            if (!automatic) Label(new Rect(170,129,600,34),Typing ? "E   Show full line      ·      Esc   Leave" : line+1 == conversation.Length ?
                "E   Finish" : "E   Continue      ·      Esc   Leave",19,Gold);
        }
        GUI.matrix = old;
    }
}


