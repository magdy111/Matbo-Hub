namespace VideoAssets.Pages;

/// <summary>The marks page shows one of the two lists; the rail decides which.</summary>
public enum MarksMode
{
    Favourites,
    Used
}

/// <summary>A page that can redraw itself when it is navigated to again.</summary>
public interface IPageRefresh
{
    void Refresh();
}
