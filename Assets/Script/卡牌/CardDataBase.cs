using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public enum CardType
{
    Mage,
    Summoner,
    Warrior,
    Samurai,
    Ranger
}


[CreateAssetMenu(fileName = "CardData", menuName = "Card System/Card Data")]
public class CardDataBase : ScriptableObject
{
    [FormerlySerializedAs("cardAllSheet")]
    public ScriptableObject cardSheetAsset;
    public int id;
    public string Cradname;
    public string effect;
    public int cost;
    public CardType cardType;
    public int price;
    [Tooltip("卡图（39x58 像素图，不随表格同步，重新生成卡牌时会保留）")]
    public Sprite cardArt;



    public void SyncFromSheet()
    {
       if(cardSheetAsset != null && id > 0 && CardSheetReflectionUtility.TryGetRowDataById(cardSheetAsset, id, out CardSheetRowData entity))
        {
            Cradname = entity.Name;
            effect = entity.Effect;
            cost = entity.Cost;
            cardType = ConvertToCardType(entity.Type);
            price = entity.Price;
        }
    }

    private CardType ConvertToCardType(int sheetType)
    {
        int enumIndex = sheetType - 1;
        if (System.Enum.IsDefined(typeof(CardType), enumIndex))
        {
            return (CardType)enumIndex;
        }

        return CardType.Mage;
    }
}
