namespace LoadTest.Helpers;

/// <summary>
/// Helpers to divide work among threads.
/// </summary>
public static class ThreadHelpers
{
    /// <summary>
    /// Get the starting and ending index of a block from a collection of items. Block sizes differ by at most one item.
    /// 99 items divided amongst 4 blocks: block 0 = (0, 23), 1 = (24, 48), 2 = (49, 73), 3 = (74, 98)
    /// If there are more blocks than items, the first blocks get one item each.
    /// Any block out of bounds will return (-1, -1).
    /// </summary>
    /// <param name="blockIndex">Index of the block of items from the collection. Zero based.</param>
    /// <param name="blockCount">How many blocks to divide the collection of items into.</param>
    /// <param name="totalCount">The total count of items in the collection.</param>
    public static (int firstIndex, int lastIndex) GetBlockStartAndEnd(int blockIndex, int blockCount, int totalCount)
    {
        var usedBlockCount = Math.Min(blockCount, totalCount);

        if (blockIndex < 0 || blockIndex >= usedBlockCount)
        {
            return (-1, -1);
        }

        return (GetStartIndex(blockIndex, usedBlockCount, totalCount), GetStartIndex(blockIndex + 1, usedBlockCount, totalCount) - 1);
    }

    /// <summary>
    /// Get the index where a thread starts when every thread cycles through the whole collection.
    /// Starts are spread evenly. Threads share starts if there are more threads than items.
    /// </summary>
    /// <param name="threadIndex">Index of the thread. Zero based.</param>
    /// <param name="threadCount">How many threads cycle through the collection.</param>
    /// <param name="totalCount">The total count of items in the collection.</param>
    public static int GetStartIndex(int threadIndex, int threadCount, int totalCount)
    {
        return (int)((long)threadIndex * totalCount / threadCount);
    }
}
