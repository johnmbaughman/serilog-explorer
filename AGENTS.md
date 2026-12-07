# Repository conventions

- All public and internal C# types and members must have meaningful XML documentation comments, including test code, enum values, constructors, and observable property declarations. Document positional record parameters with `<param>` tags. Use `<inheritdoc />` for inherited contracts when appropriate. Do not edit generated source files.
- Use CommunityToolkit `[ObservableProperty]` and `[RelayCommand]` attributes for observable state and commands.
- Before completing work, use the `dotnet-style-enforcer` skill across the repository's C# files and apply the applicable `.editorconfig` rules. Review tool limitations rather than distorting valid code to silence false positives.
- Commit each completed implementation stage locally. Do not push unless the user requests it.
