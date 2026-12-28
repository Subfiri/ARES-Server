using Ares.Raid.World.Players;

namespace Ares.Raid.Tests.World;

public sealed class BoundedLogTests
{
    [Fact]
    public void Add_WithinCapacity_KeepsEntriesOldestFirst()
    {
        BoundedLog log = Log(3, "first", "second");

        Assert.Equal(2, log.Count);
        Assert.False(log.IsFull);
        Assert.Equal("first", log[0]);
        Assert.Equal("second", log[1]);
        Assert.Equal(["first", "second"], log);
    }

    [Fact]
    public void Add_AtCapacity_MarksFullAndEvictsOldestOnOverflow()
    {
        BoundedLog log = Log(3, "a", "b", "c");
        Assert.True(log.IsFull);
        Assert.Equal(3, log.Count);

        log.Add("d");
        log.Add("e");

        Assert.True(log.IsFull);
        Assert.Equal(3, log.Count);
        Assert.Equal(["c", "d", "e"], log);
        Assert.Equal("c", log[0]);
        Assert.Equal("e", log[2]);
    }

    [Fact]
    public void CapacityOne_ReplacesSingleEntry()
    {
        BoundedLog log = Log(1, "first");
        Assert.True(log.IsFull);
        Assert.Equal(["first"], log);

        log.Add("second");
        Assert.True(log.IsFull);
        Assert.Equal("second", Assert.Single(log));
    }

    [Fact]
    public void Copy_PreservesEntriesAndCapacityIndependently()
    {
        BoundedLog original = Log(2, "first", "second");

        BoundedLog copy = original.Copy();
        copy.Add("third");
        original.Add("other");

        Assert.Equal(["second", "other"], original);
        Assert.Equal(["second", "third"], copy);
    }

    private static BoundedLog Log(int capacity, params string[] entries)
    {
        BoundedLog log = new(capacity);
        foreach (string entry in entries)
        {
            log.Add(entry);
        }

        return log;
    }
}
