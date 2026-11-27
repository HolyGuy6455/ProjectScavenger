using UnityEngine;

namespace Scavenger.UI
{
    public static class ProfileIconHelper
    {
        public const int DefaultProfileIconId = 10001;

        public static Sprite LoadProfileIconSprite(int profileIconId)
        {
            if (DataManager.Instance == null || SpriteManager.Instance == null)
                return null;

            int resolvedId = profileIconId > 0 ? profileIconId : DefaultProfileIconId;
            UserCurrencyData data = DataManager.Instance.GetData<UserCurrencyData>("UserCurrency", resolvedId);
            if (data != null && data.itemType == UserItemType.ProfilePic && !string.IsNullOrEmpty(data.ui_resources))
            {
                return SpriteManager.Instance.LoadSprite(data.ui_resources);
            }

            // 구버전(CharId 기반) 아이콘 ID 호환용 fallback
            if (profileIconId > 0 && profileIconId < 10000)
            {
                CharData charData = DataManager.Instance.GetData<CharData>("Char", profileIconId);
                if (charData != null && !string.IsNullOrEmpty(charData.resourceSlot))
                {
                    return SpriteManager.Instance.LoadSprite(charData.resourceSlot);
                }
            }

            return null;
        }

        public static bool IsProfileIconOwned(UserCurrencyData iconData)
        {
            return iconData != null &&
                   iconData.itemType == UserItemType.ProfilePic &&
                   UserDataManager.Instance != null &&
                   UserDataManager.Instance.GetUserCurrencyAmount(iconData.id) > 0;
        }
    }
}
