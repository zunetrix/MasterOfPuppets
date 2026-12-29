namespace MasterOfPuppets;

/// <param name="IsError">The macro cannot be saved with it. For anything else, the user is asked and can save anyway.</param>
internal sealed record MacroProblem(string Text, bool IsError) {
    public static MacroProblem Error(string text) => new(text, true);
    public static MacroProblem Warning(string text) => new(text, false);
}
