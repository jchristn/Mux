namespace Test.Shared.Support
{
    /// <summary>
    /// A run of same-colored characters on one line of a rendered heatmap: one cell.
    /// </summary>
    internal sealed class UsageCellRun
    {
        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="left">The first column.</param>
        /// <param name="right">The last column, inclusive.</param>
        internal UsageCellRun(int left, int right)
        {
            Left = left;
            Right = right;
        }

        /// <summary>The first column.</summary>
        internal int Left { get; }

        /// <summary>The last column, inclusive.</summary>
        internal int Right { get; }
    }
}
