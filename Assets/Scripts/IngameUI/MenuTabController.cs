using System.Collections.Generic;
using UnityEngine;

public class MenuTabController : MonoBehaviour
{
    [Header("Menu Tab Buttons")]
    [Tooltip("자식으로 가지고 있는 메뉴 탭 버튼(MenuTabButton)들을 리스트에 넣어주세요.")]
    [SerializeField] private List<MenuTabButton> tabButtons = new List<MenuTabButton>();

    private bool _initialized;

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        EnsureInitialized();
        ShowFirstAvailableTab();
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        for (int i = 0; i < tabButtons.Count; i++)
        {
            int index = i; // 람다 클로저 문제 방지
            MenuTabButton btn = tabButtons[index];
            if (btn == null) continue;

            if (btn.IsDevelopmentBuildOnly)
            {
#if !(UNITY_EDITOR || DEVELOPMENT_BUILD)
                btn.SetHidden(true);
                continue;
#endif
            }

            // 각 버튼을 누를 때 자신의 인덱스를 ShowTab 함수에 전달하도록 연결
            btn.Initialize(() => ShowTab(index));
        }
    }

    /// <summary>표시 가능한 첫 번째 탭을 선택합니다.</summary>
    public void ShowFirstAvailableTab()
    {
        for (int i = 0; i < tabButtons.Count; i++)
        {
            if (tabButtons[i] != null && tabButtons[i].gameObject.activeSelf)
            {
                ShowTab(i);
                return;
            }
        }
    }

    /// <summary>
    /// 컨트롤러가 모든 탭 버튼에게 선택 상태를 갱신하라고 명령합니다.
    /// </summary>
    public void ShowTab(int tabIndex)
    {
        if (tabIndex < 0 || tabIndex >= tabButtons.Count
            || tabButtons[tabIndex] == null || !tabButtons[tabIndex].gameObject.activeSelf)
        {
            return;
        }

        for (int i = 0; i < tabButtons.Count; i++)
        {
            if (tabButtons[i] != null)
            {
                // 클릭한 탭의 인덱스와 일치하면 true(선택됨), 다르면 false(선택 해제)
                tabButtons[i].SetSelected(i == tabIndex);
            }
        }
    }
}
