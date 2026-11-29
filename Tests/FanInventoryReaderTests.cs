using Xunit;

namespace XinSpect.Tests;

public sealed class FanInventoryReaderTests
{
    private sealed class Node(string name, params FanChannelReading[] channels)
    {
        public string Name = name;
        public FanChannelReading[] Channels = channels;
        public List<Node> Children = [];
        public bool Fail;
        public int Updates;
    }
    private static FanChannelReading Channel(string id, string name, double? rpm) => new(id, "", name, rpm);
    private static FanInventory Read(params Node[] roots) => FanInventoryReader.ReadTree(roots, n => n.Children, n => n.Name,
        n => { n.Updates++; if (n.Fail) throw new InvalidOperationException(); }, n => n.Channels);

    [Fact]
    public void DeepChannelsZeroAndUnavailableAreNotDroppedOrRenamed()
    {
        var root = new Node("ASUS ROG RAMPAGE VI EXTREME OMEGA");
        var child = new Node("SuperIO");
        var grandchild = new Node("Controller", Channel("/fan/1", "CPU Fan #1", 1007), Channel("/fan/2", "Chassis Fan #2", 0), Channel("/fan/3", "Pump #3", null));
        root.Children.Add(child); child.Children.Add(grandchild);
        var result = Read(root);
        Assert.Equal(3, result.Channels.Count);
        Assert.Equal(new double?[] { 1007, 0, null }, result.Channels.Select(c => c.Rpm));
        Assert.Equal(new[] { "CPU Fan #1", "Chassis Fan #2", "Pump #3" }, result.Channels.Select(c => c.Sensor));
        Assert.All(result.Channels, c => Assert.Equal(root.Name + " / SuperIO / Controller", c.Device));
        Assert.Equal(1, grandchild.Updates);
    }

    [Fact]
    public void FailureCannotReuseStaleRpmAndDoesNotEraseSibling()
    {
        var broken = new Node("Broken", Channel("a", "Fan A", 3000)) { Fail = true };
        broken.Children.Add(new Node("Still readable child", Channel("b", "Fan B", 2000)));
        var sibling = new Node("GPU", Channel("c", "GPU Fan", 1099));
        var result = Read(broken, sibling);
        Assert.Null(result.Channels[0].Rpm);
        Assert.NotNull(result.Channels[0].Error);
        Assert.Equal(2000, result.Channels[1].Rpm);
        Assert.Equal(1099, result.Channels[2].Rpm);
        Assert.Single(result.Errors);
    }

    [Fact]
    public void DuplicateIdsCyclesAndInvalidValuesDoNotCreateFalseFans()
    {
        var root = new Node("Root", Channel("same", "Fan #1", 1000), Channel("same", "Alias", 1000),
            Channel("nan", "Invalid", double.NaN), Channel("inf", "Infinite", double.PositiveInfinity), Channel("negative", "Negative", -1));
        root.Children.Add(root);
        var result = Read(root);
        Assert.Equal(4, result.Channels.Count);
        Assert.Equal(1, root.Updates);
        Assert.All(result.Channels.Skip(1), c => Assert.Null(c.Rpm));
    }
}
