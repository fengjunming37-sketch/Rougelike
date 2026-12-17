using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 商店中单张卡牌的显示：传入卡牌数据，刷新卡图和效果文字。
/// </summary>
public class CardInShopView : MonoBehaviour
{
    [SerializeField] private Image cardImage;
    [SerializeField] private TMP_Text effectText;
    [SerializeField] private CardDataBase card;

    public CardDataBase Card => card;

    private void Awake()
    {
        Refresh();
    }

    public void SetCard(CardDataBase newCard)
    {
        card = newCard;
        Refresh();
    }

    private void Refresh()
    {
        Sprite art = card != null ? card.cardArt : null;

        if (cardImage != null)
        {
            cardImage.sprite = art;
            // 还没有卡图的卡隐藏图片，避免显示成白色方块
            cardImage.enabled = art != null;
        }

        if (effectText != null)
        {
            effectText.text = card != null ? card.effect : string.Empty;
        }
    }
}
