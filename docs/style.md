# Style Guide

## C#

- Target .NET Framework 4.8.
- Indent with four spaces and place opening braces on a new line.
- Use `PascalCase` for types and public members, `camelCase` for parameters and locals.
- Place `using` directives at the top of the file, followed by one blank line.
- Prefer `Task`-based methods for long-running operations.
- Log through `Microsoft.Extensions.Logging`.

## Comments

- Write comments in English, as complete and neutral sentences.
- Explain the reason or a constraint, such as Openness behavior. Do not restate the code.
- Do not commit commented-out code. The Git history keeps it.

## Tests

- Use MSTest and name files `Test<Area>.cs`.
- Keep test assets in `assets/`.

## Markdown

- Use lowercase file names with hyphens in `docs/`.
- Add a language to fenced code blocks.
- Wrap lines at about 110 characters.
