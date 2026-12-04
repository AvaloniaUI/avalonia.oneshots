namespace HarborRadar.Services;

public enum Phosphor
{
    Green,
    Amber,
}

/// <summary>Repaints the whole display in one phosphor colour.</summary>
public interface IPhosphorTheme
{
    void Apply(Phosphor phosphor);
}
