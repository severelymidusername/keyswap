namespace KeySwap.UI;

/// <summary>One tab of the window. To add a feature, implement this and list it in <see cref="Plugin"/>.</summary>
internal interface IPage
{
    string Title { get; }

    /// <summary>Controls that stay put above the scrolling area.</summary>
    void DrawToolbar()
    {
    }

    /// <summary>The scrolling contents.</summary>
    void Draw();
}
