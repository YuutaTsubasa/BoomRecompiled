namespace Boom.Titles;

public interface ITitleSource
{
    string Image { get; }
    string? DiscKey { get; }
    string? CommonKey { get; }
    string? UpdateSource => null;
}
