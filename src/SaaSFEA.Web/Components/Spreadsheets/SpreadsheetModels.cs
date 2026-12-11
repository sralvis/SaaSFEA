using System.Globalization;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Components.Spreadsheets;

/// <summary>
/// Specifies the editor/renderer kind of a spreadsheet column.
/// </summary>
public enum SpreadsheetCellKind
{
    /// <summary>Plain text or identifier cell.</summary>
    Text = 0,

    /// <summary>Floating-point numeric cell (optionally unit-aware).</summary>
    Number = 1,

    /// <summary>Integer numeric cell.</summary>
    Integer = 2,

    /// <summary>Boolean toggle checkbox cell.</summary>
    Boolean = 3,

    /// <summary>Enumerated dropdown selector cell.</summary>
    Select = 4,
}

/// <summary>
/// Severity of a cell-level validation diagnostic in <see cref="SpreadsheetGrid{TRow}"/>.
/// </summary>
public enum SpreadsheetValidationSeverity
{
    /// <summary>No validation issues.</summary>
    None = 0,

    /// <summary>Advisory warning (amber cell highlight).</summary>
    Warning = 1,

    /// <summary>Blocking error (red cell highlight).</summary>
    Error = 2,
}

/// <summary>
/// Represents a validation diagnostic attached to a specific spreadsheet cell.
/// </summary>
/// <param name="Severity">Error or warning severity.</param>
/// <param name="Message">Tooltip message describing the issue.</param>
public sealed record SpreadsheetCellValidation(
    SpreadsheetValidationSeverity Severity,
    string Message);

/// <summary>
/// Represents a selectable item in a <see cref="SpreadsheetCellKind.Select"/> or datalist-assisted cell.
/// </summary>
/// <param name="Value">Committed string value.</param>
/// <param name="Label">Display label shown in the dropdown menu.</param>
public sealed record SpreadsheetSelectOption(string Value, string Label);

/// <summary>
/// Represents a zero-based cell coordinate in a spreadsheet grid.
/// </summary>
public readonly record struct SpreadsheetCellCoord(int Row, int Col);

/// <summary>
/// Represents an inclusive rectangular multi-cell selection range.
/// </summary>
public readonly record struct SpreadsheetCellRange
{
    /// <summary>Initializes a normalized <see cref="SpreadsheetCellRange"/> from anchor and focus cells.</summary>
    public SpreadsheetCellRange(int anchorRow, int anchorCol, int focusRow, int focusCol)
    {
        TopRow = Math.Min(anchorRow, focusRow);
        BottomRow = Math.Max(anchorRow, focusRow);
        LeftCol = Math.Min(anchorCol, focusCol);
        RightCol = Math.Max(anchorCol, focusCol);
    }

    /// <summary>Gets the minimum selected row index.</summary>
    public int TopRow { get; }

    /// <summary>Gets the maximum selected row index.</summary>
    public int BottomRow { get; }

    /// <summary>Gets the minimum selected column index.</summary>
    public int LeftCol { get; }

    /// <summary>Gets the maximum selected column index.</summary>
    public int RightCol { get; }

    /// <summary>Gets the number of selected rows.</summary>
    public int RowCount => (BottomRow - TopRow) + 1;

    /// <summary>Gets the number of selected columns.</summary>
    public int ColCount => (RightCol - LeftCol) + 1;

    /// <summary>Gets whether the range contains exactly one cell.</summary>
    public bool IsSingleCell => TopRow == BottomRow && LeftCol == RightCol;

    /// <summary>Returns whether (<paramref name="row"/>, <paramref name="col"/>) lies inside this range.</summary>
    public bool Contains(int row, int col) =>
        row >= TopRow && row <= BottomRow && col >= LeftCol && col <= RightCol;
}

/// <summary>
/// Represents a single pending cell edit inside an atomic batch edit/paste/fill-down operation.
/// </summary>
/// <param name="RowIndex">Zero-based target row index (may exceed current row count when auto-appending paste rows).</param>
/// <param name="RowKey">Existing row key, or <c>null</c> when targeting an auto-appended new row.</param>
/// <param name="ColumnKey">Target column key.</param>
/// <param name="RawText">Raw display text in <paramref name="ActiveUnit"/>.</param>
/// <param name="ActiveUnit">Unit option currently active in the target column's header.</param>
public sealed record SpreadsheetCellEdit(
    int RowIndex,
    string? RowKey,
    string ColumnKey,
    string RawText,
    SpreadsheetUnitOption ActiveUnit);

/// <summary>
/// Describes a batch of cell edits submitted atomically by <see cref="SpreadsheetGrid{TRow}"/>.
/// </summary>
public sealed record SpreadsheetBatchEditRequest(
    string ActionLabel,
    IReadOnlyList<SpreadsheetCellEdit> Edits);

/// <summary>
/// Reports per-cell error messages from a batch edit/paste/fill-down handler so invalid cells
/// stay highlighted with their draft values while valid edits commit cleanly.
/// </summary>
public sealed record SpreadsheetBatchEditResult
{
    /// <summary>Gets an empty successful result.</summary>
    public static SpreadsheetBatchEditResult Success { get; } = new();

    /// <summary>Gets per-cell validation errors keyed by <c>(RowIndex, ColumnKey)</c>.</summary>
    public IReadOnlyDictionary<(int RowIndex, string ColumnKey), string> CellErrors { get; init; } =
        new Dictionary<(int, string), string>();

    /// <summary>Gets an optional summary error message displayed in the grid status strip.</summary>
    public string? SummaryMessage { get; init; }

    /// <summary>Gets whether all cell edits succeeded without errors.</summary>
    public bool HasErrors => CellErrors.Count > 0 || !string.IsNullOrWhiteSpace(SummaryMessage);
}

/// <summary>
/// Defines metadata, formatting, unit behavior, and validation hooks for one column of <see cref="SpreadsheetGrid{TRow}"/>.
/// </summary>
/// <typeparam name="TRow">The immutable row data type.</typeparam>
public sealed class SpreadsheetColumn<TRow>
{
    /// <summary>Gets or sets the stable unique column key.</summary>
    public required string Key { get; init; }

    /// <summary>Gets or sets the column header label.</summary>
    public required string Header { get; init; }

    /// <summary>Gets or sets the hover tooltip explaining the engineering meaning and valid range.</summary>
    public required string Tooltip { get; init; }

    /// <summary>Gets or sets the cell data/editor kind.</summary>
    public SpreadsheetCellKind Kind { get; init; } = SpreadsheetCellKind.Text;

    /// <summary>Gets or sets the physical dimension for inline unit headers and live conversion.</summary>
    public SpreadsheetUnitKind UnitKind { get; init; } = SpreadsheetUnitKind.None;

    /// <summary>Gets or sets the display decimal places for <see cref="SpreadsheetCellKind.Number"/> (<c>-1</c> for compact general format).</summary>
    public int DecimalPlaces { get; init; } = 3;

    /// <summary>Gets or sets whether the entire column is read-only.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>Gets or sets an optional per-row read-only predicate.</summary>
    public Func<TRow, bool>? IsCellReadOnly { get; init; }

    /// <summary>Gets or sets an optional CSS width hint (e.g., <c>"92px"</c>).</summary>
    public string? WidthCss { get; init; }

    /// <summary>Gets or sets the text value accessor for <see cref="SpreadsheetCellKind.Text"/> or <see cref="SpreadsheetCellKind.Select"/>.</summary>
    public Func<TRow, string?>? GetText { get; init; }

    /// <summary>Gets or sets the canonical SI double accessor for <see cref="SpreadsheetCellKind.Number"/>.</summary>
    public Func<TRow, double?>? GetSiDouble { get; init; }

    /// <summary>Gets or sets the integer accessor for <see cref="SpreadsheetCellKind.Integer"/>.</summary>
    public Func<TRow, int?>? GetInt { get; init; }

    /// <summary>Gets or sets the boolean accessor for <see cref="SpreadsheetCellKind.Boolean"/>.</summary>
    public Func<TRow, bool>? GetBool { get; init; }

    /// <summary>Gets or sets static dropdown/datalist options.</summary>
    public IReadOnlyList<SpreadsheetSelectOption>? SelectOptions { get; init; }

    /// <summary>Gets or sets dynamic dropdown/datalist options (e.g., node/material/section IDs).</summary>
    public Func<IReadOnlyList<SpreadsheetSelectOption>>? DynamicSelectOptions { get; init; }

    /// <summary>Gets or sets whether a text cell uses an HTML datalist dropdown while allowing arbitrary paste/typing.</summary>
    public bool UseDatalist { get; init; }

    /// <summary>Gets or sets an optional per-cell dynamic tooltip resolver.</summary>
    public Func<TRow, string?>? GetCellTooltip { get; init; }

    /// <summary>Gets or sets an optional display formatter override.</summary>
    public Func<TRow, SpreadsheetUnitOption, string>? FormatDisplayOverride { get; init; }

    /// <summary>Gets whether numeric values should be right-aligned in monospace font.</summary>
    public bool IsNumericAligned => Kind is SpreadsheetCellKind.Number or SpreadsheetCellKind.Integer;

    /// <summary>Resolves static or dynamic dropdown options for this column.</summary>
    public IReadOnlyList<SpreadsheetSelectOption> ResolveOptions() =>
        DynamicSelectOptions?.Invoke() ?? SelectOptions ?? [];

    /// <summary>Returns whether this cell is read-only for <paramref name="row"/>.</summary>
    public bool IsEffectiveReadOnly(TRow row) =>
        IsReadOnly || (IsCellReadOnly is not null && IsCellReadOnly(row));

    /// <summary>Formats <paramref name="row"/> for display and clipboard copy using <paramref name="unitOption"/>.</summary>
    public string FormatCell(TRow row, SpreadsheetUnitOption unitOption)
    {
        if (FormatDisplayOverride is not null)
        {
            return FormatDisplayOverride(row, unitOption);
        }

        switch (Kind)
        {
            case SpreadsheetCellKind.Boolean:
                return (GetBool?.Invoke(row) ?? false) ? "TRUE" : "FALSE";

            case SpreadsheetCellKind.Integer:
                int? iv = GetInt?.Invoke(row);
                return iv.HasValue ? iv.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;

            case SpreadsheetCellKind.Number:
                double? si = GetSiDouble?.Invoke(row);
                if (!si.HasValue)
                {
                    return string.Empty;
                }

                double display = UnitKind == SpreadsheetUnitKind.None ? si.Value : unitOption.FromSi(si.Value);
                return SpreadsheetUnitCatalog.FormatDisplayNumber(display, DecimalPlaces);

            default:
                return GetText?.Invoke(row) ?? string.Empty;
        }
    }

    /// <summary>Formats <paramref name="row"/> for editor input initialization (preserving full editable precision when needed).</summary>
    public string FormatForEditor(TRow row, SpreadsheetUnitOption unitOption)
    {
        if (Kind != SpreadsheetCellKind.Number)
        {
            return FormatCell(row, unitOption);
        }

        double? si = GetSiDouble?.Invoke(row);
        if (!si.HasValue)
        {
            return string.Empty;
        }

        double display = UnitKind == SpreadsheetUnitKind.None ? si.Value : unitOption.FromSi(si.Value);
        if (!double.IsFinite(display))
        {
            return string.Empty;
        }

        double normalized = Math.Abs(display) < 1e-14 ? 0.0 : display;
        return normalized.ToString("G10", CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Pure helper methods for keyboard cursor navigation and rectangular selection bounds in spreadsheets.
/// </summary>
public static class SpreadsheetNavigationHelper
{
    /// <summary>
    /// Computes the next cell coordinate for arrow, Tab, Enter, Home, or End navigation.
    /// </summary>
    public static SpreadsheetCellCoord MoveCursor(
        int row,
        int col,
        int rowCount,
        int colCount,
        string key,
        bool shiftKey,
        bool ctrlKey)
    {
        if (rowCount <= 0 || colCount <= 0)
        {
            return new SpreadsheetCellCoord(0, 0);
        }

        int r = Math.Clamp(row, 0, rowCount - 1);
        int c = Math.Clamp(col, 0, colCount - 1);

        switch (key)
        {
            case "ArrowUp":
                r = ctrlKey ? 0 : Math.Max(0, r - 1);
                break;
            case "ArrowDown":
                r = ctrlKey ? rowCount - 1 : Math.Min(rowCount - 1, r + 1);
                break;
            case "ArrowLeft":
                c = ctrlKey ? 0 : Math.Max(0, c - 1);
                break;
            case "ArrowRight":
                c = ctrlKey ? colCount - 1 : Math.Min(colCount - 1, c + 1);
                break;
            case "Tab":
                if (shiftKey)
                {
                    if (c > 0)
                    {
                        c--;
                    }
                    else if (r > 0)
                    {
                        r--;
                        c = colCount - 1;
                    }
                }
                else
                {
                    if (c < colCount - 1)
                    {
                        c++;
                    }
                    else if (r < rowCount - 1)
                    {
                        r++;
                        c = 0;
                    }
                }

                break;
            case "Enter":
                r = shiftKey ? Math.Max(0, r - 1) : Math.Min(rowCount - 1, r + 1);
                break;
            case "Home":
                if (ctrlKey)
                {
                    r = 0;
                }

                c = 0;
                break;
            case "End":
                if (ctrlKey)
                {
                    r = rowCount - 1;
                }

                c = colCount - 1;
                break;
            case "PageUp":
                r = Math.Max(0, r - 10);
                break;
            case "PageDown":
                r = Math.Min(rowCount - 1, r + 10);
                break;
        }

        return new SpreadsheetCellCoord(r, c);
    }

    /// <summary>
    /// Parses a finite display number from user/clipboard input (allowing invariant numbers and thousands separators).
    /// </summary>
    public static bool TryParseFiniteDouble(string? raw, out double value)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = 0.0;
            return false;
        }

        string trimmed = raw.Trim();
        if (double.TryParse(trimmed, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value) &&
            double.IsFinite(value))
        {
            return true;
        }

        value = 0.0;
        return false;
    }

    /// <summary>
    /// Parses a boolean value from spreadsheet/Excel text (<c>true/false</c>, <c>1/0</c>, <c>yes/no</c>, <c>fix/rel</c>).
    /// </summary>
    public static bool TryParseBoolean(string? raw, out bool value)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = false;
            return false;
        }

        switch (raw.Trim().ToUpperInvariant())
        {
            case "TRUE":
            case "T":
            case "1":
            case "YES":
            case "Y":
            case "ON":
            case "●":
            case "RELEASED":
            case "REL":
                value = true;
                return true;

            case "FALSE":
            case "F":
            case "0":
            case "NO":
            case "N":
            case "OFF":
            case "○":
            case "FIXED":
            case "FIX":
                value = false;
                return true;

            default:
                value = false;
                return false;
        }
    }
}
