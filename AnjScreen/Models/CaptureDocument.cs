using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnjScreen.Models;

public enum DocumentChangeKind
{
    Added,
    Removed,
    Moved,
    Modified,
    Reset,
}

public sealed class DocumentChangedEventArgs(DocumentChangeKind kind, Annotation? annotation) : EventArgs
{
    public DocumentChangeKind Kind { get; } = kind;
    public Annotation? Annotation { get; } = annotation;
}

/// <summary>
/// The editable capture: image size, metadata and the ordered annotation layers (first = bottom).
/// The background pixels live in <c>original.png</c> next to the serialized document.
/// </summary>
public sealed class CaptureDocument
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Archive name, e.g. <c>2026-12-11_093512_7f3a</c>.</summary>
    public string Id { get; set; } = string.Empty;

    public DateTimeOffset Created { get; set; } = DateTimeOffset.Now;

    public int Width { get; set; }

    public int Height { get; set; }

    /// <summary>
    /// Where the visible area starts inside <c>original.png</c> (0, 0 when not cropped). <see cref="Width"/> and
    /// <see cref="Height"/> are the visible size. Cropping never changes original.png, so it can be undone or removed.
    /// </summary>
    public int CropX { get; set; }

    public int CropY { get; set; }

    /// <summary>
    /// Shows a different area of the original: <paramref name="x"/>, <paramref name="y"/> in original-image pixels.
    /// Layers move with the image, so they stay on the same spot of the picture; layers outside the new area are
    /// kept (just not visible in the image) and come back when the crop is removed.
    /// </summary>
    public void SetCrop(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "The crop area must not be empty.");
        }

        int dx = x - CropX, dy = y - CropY;
        foreach (var annotation in Items)
        {
            annotation.Offset(-dx, -dy);
        }

        CropX = x;
        CropY = y;
        Width = width;
        Height = height;
        Raise(DocumentChangeKind.Reset, null);
    }

    [JsonIgnore]
    public IReadOnlyList<Annotation> Annotations => Items;

    [JsonInclude]
    [JsonPropertyName("annotations")]
    private List<Annotation> Items { get; set; } = [];

    /// <summary>Raised after any change to the layers, so views can redraw.</summary>
    public event EventHandler<DocumentChangedEventArgs>? Changed;

    public int IndexOf(Annotation annotation) => Items.IndexOf(annotation);

    public void Insert(int index, Annotation annotation)
    {
        Items.Insert(index, annotation);
        Raise(DocumentChangeKind.Added, annotation);
    }

    public void Add(Annotation annotation) => Insert(Items.Count, annotation);

    public void RemoveAt(int index)
    {
        var removed = Items[index];
        Items.RemoveAt(index);
        Raise(DocumentChangeKind.Removed, removed);
    }

    public void Move(int oldIndex, int newIndex)
    {
        var item = Items[oldIndex];
        Items.RemoveAt(oldIndex);
        Items.Insert(newIndex, item);
        Raise(DocumentChangeKind.Moved, item);
    }

    /// <summary>Tell listeners that an annotation's geometry, style, text or visibility changed.</summary>
    public void NotifyModified(Annotation annotation) => Raise(DocumentChangeKind.Modified, annotation);

    private void Raise(DocumentChangeKind kind, Annotation? annotation) =>
        Changed?.Invoke(this, new DocumentChangedEventArgs(kind, annotation));

    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static CaptureDocument FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<CaptureDocument>(json, JsonOptions)
            ?? throw new JsonException("Empty capture document.");
        if (doc.SchemaVersion > CurrentSchemaVersion)
        {
            throw new JsonException($"Capture document schema {doc.SchemaVersion} is newer than this app supports.");
        }

        if (doc.Width <= 0 || doc.Height <= 0)
        {
            throw new JsonException("Capture document has no image size.");
        }

        return doc;
    }
}
