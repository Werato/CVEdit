using System.Text.Encodings.Web;

internal sealed class TemplateRenderer
{
    private readonly Dictionary<string, string> templates = Directory
        .GetFiles(Path.Combine(AppContext.BaseDirectory, "Templates"), "*.html")
        .ToDictionary(path => Path.GetFileNameWithoutExtension(path), File.ReadAllText);

    // Encode braces as well, so input cannot introduce another placeholder.
    private static string E(string? value) => HtmlEncoder.Default.Encode(value ?? "")
        .Replace("{", "&#123;").Replace("}", "&#125;");

    private string Fill(string template, params (string Key, string Value)[] values)
    {
        var result = templates[template];
        foreach (var (key, value) in values)
            result = result.Replace("{{" + key + "}}", value, StringComparison.Ordinal);
        return result;
    }

    private string List(string[]? items) => items is { Length: > 0 }
        ? Fill("List", ("ITEMS", string.Concat(items.Select(x => Fill("ListItem", ("TEXT", E(x))))))) : "";

    public string RenderLetter(Letter letter) => Fill("CoverLetter",
        ("NAME", E(letter.Name)), ("RECIPIENT", E(letter.Recipient)), ("BODY", E(letter.Body)));

    public string RenderCv(Resume cv) => Fill("Resume",
        ("NAME", E(cv.Name)), ("TITLE", E(cv.Title)), ("CONTACT", E(cv.Contact)),
        ("SUMMARY", E(cv.Summary)),
        ("SKILLS", List(cv.Skills)),
        ("EXPERIENCE", string.Concat((cv.Experience ?? []).Select(x => Fill("Experience",
            ("ROLE", E(x.Role)), ("COMPANY", E(x.Company)), ("PERIOD", E(x.Period)), ("HIGHLIGHTS", List(x.Highlights)))))),
        ("PROJECTS", string.Concat((cv.Projects ?? []).Select(x => Fill("Project",
            ("NAME", E(x.Name)), ("DESCRIPTION", E(x.Description)), ("TECHNOLOGIES", List(x.Technologies)), ("URL", E(x.Url)))))),
        ("EDUCATION", List(cv.Education)),
        ("CERTIFICATIONS", List(cv.Certifications)),
        ("LANGUAGES", List(cv.Languages)));
}
