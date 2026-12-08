# GitHub Copilot Instructions

## Code review

When reviewing a pull request, use the curated review guidance in `.github/guidelines/` as a source of repository-specific review rules, shared with Agency Review.

- For each changed file, read the `applyTo` frontmatter in the guideline files and apply the enabled rules whose scope matches that file.
- Use each applicable rule's Detection Instructions, exceptions, and examples to assess whether the pull request introduces an actionable issue. Do not report pre-existing issues or infer violations solely because code differs from an example.
- Treat these guidelines as supplemental to the normal review criteria and other applicable repository instructions. Do not invent findings when a rule is ambiguous or does not apply.
