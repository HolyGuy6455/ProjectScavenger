namespace Scavenger.UI
{
    /// <summary>
    /// 아웃게임 전역 리프레시 시 함께 갱신될 패널/팝업 컴포넌트가 구현하는 인터페이스입니다.
    /// </summary>
    public interface IOutGameRefreshable
    {
        void RefreshOutGameUI();
    }
}
