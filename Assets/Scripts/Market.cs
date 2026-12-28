using UnityEngine;
using UnityEngine.InputSystem;
using static VillagePanel;

public sealed partial class PlayerEquipment
{
    static readonly (Gear item, int price)[] stock = {
        (Gear.Axe,10), (Gear.Pickaxe,30), (Gear.Shirt,15), (Gear.Pants,14), (Gear.Boots,12)
    };
    MainQuest shop;
    static Rect BuyBox(int i) => new Rect(615,119+i*61,154,42);

    internal void OpenShop(MainQuest quest)
    {
        shop = quest;
        selected = -1;
        notice = null;
        Open = true;
        Focused = false;
    }

    void ShopInput(Keyboard keys)
    {
        var p = Pointer();
        bool click = Mouse.current?.leftButton.wasPressedThisFrame == true;
        if ((keys != null && (keys.escapeKey.wasPressedThisFrame || keys.eKey.wasPressedThisFrame ||
            keys.tabKey.wasPressedThisFrame || keys.iKey.wasPressedThisFrame)) || (click && CloseBox.Contains(p)))
        {
            shop = null;
            Open = false;
            notice = null;
            return;
        }
        if (!click) return;
        for (int i = 0; i < stock.Length; i++)
            if (BuyBox(i).Contains(p)) { Buy(i); return; }
    }

    void Buy(int i)
    {
        var (item,price) = stock[i];
        if (sold[i]) return;
        if (shop.Coins < price) { notice = "Not enough coins."; return; }
        int slot = item == Gear.Axe && items[Right] == Gear.Empty && !HasPickaxe
            ? Right : System.Array.IndexOf(items,Gear.Empty,Bag);
        // Spending the last of a purse frees its slot for what was bought.
        bool emptiesPurse = shop.Coins == price;
        if (slot < 0 && !emptiesPurse) { notice = "Free a backpack slot first."; return; }
        if (!shop.Purchase(price,item == Gear.Axe)) return;
        if (slot < 0) slot = System.Array.IndexOf(items,Gear.Empty,Bag);
        sold[i] = true;
        if (display[i]) display[i].SetActive(false);
        items[slot] = item;
        stackCounts[slot] = 0;
        Apply();
        notice = Names[(int)item] + (slot == Right ? " equipped." : " added to backpack.");
    }

    void DrawShop(Vector2 pointer)
    {
        Label(new Rect(30,12,375,50),"Market trader",32,Gold);
        Label(new Rect(520,19,205,36),$"Purse   ·   {shop.Coins} coins",21,Gold,false,true);
        Label(CloseBox,"×",27,CloseBox.Contains(pointer) ? Gold : Muted,false,true);
        Fill(new Rect(28,72,764,1),Border);
        Label(new Rect(50,76,290,28),"Goods",17,Muted);
        Label(new Rect(440,76,145,28),"Price",17,Muted,false,true);
        for (int i = 0; i < stock.Length; i++)
        {
            var (item,price) = stock[i];
            bool affordable = !sold[i] && shop.Coins >= price;
            var button = BuyBox(i);
            float y = button.y-6;
            VillagePanel.Fill(new Rect(28,y,764,54),Slot);
            GUI.DrawTexture(new Rect(46,y+4,46,46),icons[(int)item]);
            Label(new Rect(110,y,315,54),Names[(int)item],21,Paper);
            Label(new Rect(440,y,145,54),price+" coins",19,affordable ? Gold : Muted,false,true);
            VillagePanel.Fill(button,affordable ? (button.Contains(pointer) ? Paper : Gold) : HoveredSlot);
            Label(button,sold[i] ? "Sold out" : affordable ? "Buy" : "Need "+(price-shop.Coins)+" more",18,affordable ? Ink : Muted,false,true);
        }
        Fill(new Rect(28,426,764,1),Border);
        Label(new Rect(30,435,570,36),notice ?? "Select Buy to purchase an item.",18,Gold);
        Label(new Rect(608,435,183,36),"E   /   Esc    Close",18,Paper,false,true);
    }
}
