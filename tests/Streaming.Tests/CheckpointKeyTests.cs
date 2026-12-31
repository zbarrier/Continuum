namespace Continuum.Streaming.Tests;

public class CheckpointKeyTests
{
    [Fact]
    public void Text_form_puts_the_source_connection_first()
        => Assert.Equal("shared-eu-1/Orders/0", new CheckpointKey("shared-eu-1", "Orders", "0").ToString());

    [Fact]
    public void Names_holding_dashes_do_not_collide()
        => Assert.NotEqual(new CheckpointKey("a-b", "c", "0").ToString(), new CheckpointKey("a", "b-c", "0").ToString());

    [Fact]
    public void Keys_with_the_same_names_are_equal()
        => Assert.Equal(new CheckpointKey("a", "b", "0"), new CheckpointKey("a", "b", "0"));

    [Theory]
    [InlineData("", "Orders", "0")]
    [InlineData("kurrentdb", " ", "0")]
    [InlineData("kurrentdb", "Orders", "")]
    [InlineData("kurrent/db", "Orders", "0")]
    [InlineData("kurrent|db", "Orders", "0")]
    [InlineData("kurrentdb", "Orders", "0/1")]
    public void Names_that_are_blank_or_make_the_key_ambiguous_are_rejected(string connection, string subscription, string partition)
        => Assert.Throws<ArgumentException>(() => new CheckpointKey(connection, subscription, partition));
}
