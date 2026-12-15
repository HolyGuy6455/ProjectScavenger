namespace Scavenger.UI
{
    /// <summary>
    /// 뒤로가기(ESC/모바일 Back)로 팝업을 닫을 때 기본 ClosePopup 대신 고유 종료 로직을 수행하는 인터페이스입니다.
    /// </summary>
    public interface IOutGameBackHandler
    {
        void HandleBack();
    }
}
