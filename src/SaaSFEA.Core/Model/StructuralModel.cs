using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Stores structural model metadata and global solver settings.
/// </summary>
public sealed record StructuralModelMetadata
{
    /// <summary>Gets the model title.</summary>
    public string Title { get; init; } = "Untitled Structural Model";

    /// <summary>Gets an optional model description.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the preferred display unit preset for UI presentation.</summary>
    public UnitPreset DisplayUnitPreset { get; init; } = UnitPreset.KipFt;

    /// <summary>Gets the gravitational acceleration magnitude in m/s² (defaults to <c>9.80665</c>).</summary>
    public double GravityMetersPerSecondSquared { get; init; } = 9.80665;
}

/// <summary>
/// Represents the canonical, immutable intermediate representation (IR) of a 1D/2D/3D structural model
/// in SI units, suitable for thread-safe solver execution, undo/redo snapshots, and serialization.
/// </summary>
public sealed record StructuralModel
{
    /// <summary>Gets an empty <see cref="StructuralModel"/>.</summary>
    public static StructuralModel Empty { get; } = new();

    /// <summary>Gets the model metadata and unit/gravity settings.</summary>
    public StructuralModelMetadata Metadata { get; init; } = new();

    /// <summary>Gets the immutable dictionary of nodes keyed by <see cref="StructuralNode.Id"/>.</summary>
    public ImmutableDictionary<string, StructuralNode> Nodes { get; init; } =
        ImmutableDictionary<string, StructuralNode>.Empty;

    /// <summary>Gets the immutable dictionary of materials keyed by <see cref="Material.Id"/>.</summary>
    public ImmutableDictionary<string, Material> Materials { get; init; } =
        ImmutableDictionary<string, Material>.Empty;

    /// <summary>Gets the immutable dictionary of cross-sections keyed by <see cref="CrossSection.Id"/>.</summary>
    public ImmutableDictionary<string, CrossSection> CrossSections { get; init; } =
        ImmutableDictionary<string, CrossSection>.Empty;

    /// <summary>Gets the immutable dictionary of frame/truss members keyed by <see cref="FrameMember.Id"/>.</summary>
    public ImmutableDictionary<string, FrameMember> Members { get; init; } =
        ImmutableDictionary<string, FrameMember>.Empty;

    /// <summary>Gets the immutable dictionary of 3-node/4-node flat shell elements keyed by <see cref="ShellElement.Id"/>.</summary>
    public ImmutableDictionary<string, ShellElement> Shells { get; init; } =
        ImmutableDictionary<string, ShellElement>.Empty;

    /// <summary>Gets the immutable dictionary of nodal supports keyed by <see cref="NodalSupport.Id"/>.</summary>
    public ImmutableDictionary<string, NodalSupport> Supports { get; init; } =
        ImmutableDictionary<string, NodalSupport>.Empty;

    /// <summary>Gets the immutable dictionary of load cases keyed by <see cref="LoadCase.Id"/>.</summary>
    public ImmutableDictionary<string, LoadCase> LoadCases { get; init; } =
        ImmutableDictionary<string, LoadCase>.Empty;

    /// <summary>Gets the immutable dictionary of nodal loads keyed by <see cref="NodalLoad.Id"/>.</summary>
    public ImmutableDictionary<string, NodalLoad> NodalLoads { get; init; } =
        ImmutableDictionary<string, NodalLoad>.Empty;

    /// <summary>Gets the immutable dictionary of member point loads keyed by <see cref="MemberPointLoad.Id"/>.</summary>
    public ImmutableDictionary<string, MemberPointLoad> MemberPointLoads { get; init; } =
        ImmutableDictionary<string, MemberPointLoad>.Empty;

    /// <summary>Gets the immutable dictionary of member distributed loads keyed by <see cref="MemberDistributedLoad.Id"/>.</summary>
    public ImmutableDictionary<string, MemberDistributedLoad> MemberDistributedLoads { get; init; } =
        ImmutableDictionary<string, MemberDistributedLoad>.Empty;

    /// <summary>Gets the immutable dictionary of member thermal loads keyed by <see cref="MemberThermalLoad.Id"/>.</summary>
    public ImmutableDictionary<string, MemberThermalLoad> MemberThermalLoads { get; init; } =
        ImmutableDictionary<string, MemberThermalLoad>.Empty;

    /// <summary>Gets the immutable dictionary of shell area pressure loads keyed by <see cref="AreaPressureLoad.Id"/>.</summary>
    public ImmutableDictionary<string, AreaPressureLoad> AreaPressureLoads { get; init; } =
        ImmutableDictionary<string, AreaPressureLoad>.Empty;

    /// <summary>Gets the immutable dictionary of load combinations keyed by <see cref="LoadCombination.Id"/>.</summary>
    public ImmutableDictionary<string, LoadCombination> LoadCombinations { get; init; } =
        ImmutableDictionary<string, LoadCombination>.Empty;

    /// <summary>Gets the immutable dictionary of master-slave rigid diaphragm constraints keyed by <see cref="RigidDiaphragm.Id"/>.</summary>
    public ImmutableDictionary<string, RigidDiaphragm> RigidDiaphragms { get; init; } =
        ImmutableDictionary<string, RigidDiaphragm>.Empty;

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified node added or replaced.</summary>
    public StructuralModel WithNode(StructuralNode node) =>
        this with { Nodes = Nodes.SetItem(node.Id, node) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified node removed.</summary>
    public StructuralModel WithoutNode(string nodeId) =>
        this with { Nodes = Nodes.Remove(nodeId) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified material added or replaced.</summary>
    public StructuralModel WithMaterial(Material material) =>
        this with { Materials = Materials.SetItem(material.Id, material) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified cross-section added or replaced.</summary>
    public StructuralModel WithCrossSection(CrossSection section) =>
        this with { CrossSections = CrossSections.SetItem(section.Id, section) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified member added or replaced.</summary>
    public StructuralModel WithMember(FrameMember member) =>
        this with { Members = Members.SetItem(member.Id, member) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified member removed.</summary>
    public StructuralModel WithoutMember(string memberId) =>
        this with { Members = Members.Remove(memberId) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified shell element added or replaced.</summary>
    public StructuralModel WithShell(ShellElement shell) =>
        this with { Shells = Shells.SetItem(shell.Id, shell) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified shell element removed.</summary>
    public StructuralModel WithoutShell(string shellId) =>
        this with { Shells = Shells.Remove(shellId) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified support added or replaced.</summary>
    public StructuralModel WithSupport(NodalSupport support) =>
        this with { Supports = Supports.SetItem(support.Id, support) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified load case added or replaced.</summary>
    public StructuralModel WithLoadCase(LoadCase loadCase) =>
        this with { LoadCases = LoadCases.SetItem(loadCase.Id, loadCase) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified nodal load added or replaced.</summary>
    public StructuralModel WithNodalLoad(NodalLoad load) =>
        this with { NodalLoads = NodalLoads.SetItem(load.Id, load) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified member point load added or replaced.</summary>
    public StructuralModel WithMemberPointLoad(MemberPointLoad load) =>
        this with { MemberPointLoads = MemberPointLoads.SetItem(load.Id, load) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified member distributed load added or replaced.</summary>
    public StructuralModel WithMemberDistributedLoad(MemberDistributedLoad load) =>
        this with { MemberDistributedLoads = MemberDistributedLoads.SetItem(load.Id, load) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified member thermal load added or replaced.</summary>
    public StructuralModel WithMemberThermalLoad(MemberThermalLoad load) =>
        this with { MemberThermalLoads = MemberThermalLoads.SetItem(load.Id, load) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified area pressure load added or replaced.</summary>
    public StructuralModel WithAreaPressureLoad(AreaPressureLoad load) =>
        this with { AreaPressureLoads = AreaPressureLoads.SetItem(load.Id, load) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified area pressure load removed.</summary>
    public StructuralModel WithoutAreaPressureLoad(string loadId) =>
        this with { AreaPressureLoads = AreaPressureLoads.Remove(loadId) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified load combination added or replaced.</summary>
    public StructuralModel WithLoadCombination(LoadCombination combination) =>
        this with { LoadCombinations = LoadCombinations.SetItem(combination.Id, combination) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified rigid diaphragm added or replaced.</summary>
    public StructuralModel WithRigidDiaphragm(RigidDiaphragm diaphragm) =>
        this with { RigidDiaphragms = RigidDiaphragms.SetItem(diaphragm.Id, diaphragm) };

    /// <summary>Returns a new <see cref="StructuralModel"/> with the specified rigid diaphragm removed.</summary>
    public StructuralModel WithoutRigidDiaphragm(string diaphragmId) =>
        this with { RigidDiaphragms = RigidDiaphragms.Remove(diaphragmId) };

    /// <summary>
    /// Generates and attaches ASCE 7-22 LRFD and/or ASD load combinations from the current <see cref="LoadCases"/>.
    /// </summary>
    public StructuralModel WithGeneratedAsce722Combinations(
        bool includeLrfd = true,
        bool includeAsd = true,
        bool includeLateralReversals = true)
    {
        IReadOnlyList<LoadCombination> generated = Asce722LoadCombinationGenerator.Generate(
            LoadCases.Values,
            includeLrfd,
            includeAsd,
            includeLateralReversals);

        ImmutableDictionary<string, LoadCombination>.Builder builder = LoadCombinations.ToBuilder();
        foreach (LoadCombination combo in generated)
        {
            builder[combo.Id] = combo;
        }

        return this with { LoadCombinations = builder.ToImmutable() };
    }

    /// <summary>
    /// Validates the structural model's referential integrity, geometry, and boundary conditions.
    /// </summary>
    public ModelValidationResult Validate() => StructuralModelValidator.Validate(this);
}

/// <summary>
/// Provides an observable, UI-bindable wrapper around <see cref="StructuralModel"/> for Blazor WASM
/// spreadsheets and 3D viewports, raising <see cref="INotifyPropertyChanged"/> and <see cref="ModelChanged"/>
/// while producing immutable <see cref="StructuralModel"/> snapshots for solver execution.
/// </summary>
public sealed class ObservableStructuralModel : INotifyPropertyChanged
{
    private StructuralModelMetadata _metadata = new();

    /// <summary>Occurs when metadata or any structural entity collection changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Occurs whenever any part of the observable model is mutated.</summary>
    public event EventHandler? ModelChanged;

    /// <summary>Gets or sets the model metadata.</summary>
    public StructuralModelMetadata Metadata
    {
        get => _metadata;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!Equals(_metadata, value))
            {
                _metadata = value;
                OnPropertyChanged();
                ModelChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Gets the observable collection of nodes.</summary>
    public ObservableCollection<StructuralNode> Nodes { get; } = [];

    /// <summary>Gets the observable collection of materials.</summary>
    public ObservableCollection<Material> Materials { get; } = [];

    /// <summary>Gets the observable collection of cross-sections.</summary>
    public ObservableCollection<CrossSection> CrossSections { get; } = [];

    /// <summary>Gets the observable collection of frame/truss members.</summary>
    public ObservableCollection<FrameMember> Members { get; } = [];

    /// <summary>Gets the observable collection of 3-node/4-node shell elements.</summary>
    public ObservableCollection<ShellElement> Shells { get; } = [];

    /// <summary>Gets the observable collection of nodal supports.</summary>
    public ObservableCollection<NodalSupport> Supports { get; } = [];

    /// <summary>Gets the observable collection of load cases.</summary>
    public ObservableCollection<LoadCase> LoadCases { get; } = [];

    /// <summary>Gets the observable collection of nodal loads.</summary>
    public ObservableCollection<NodalLoad> NodalLoads { get; } = [];

    /// <summary>Gets the observable collection of member point loads.</summary>
    public ObservableCollection<MemberPointLoad> MemberPointLoads { get; } = [];

    /// <summary>Gets the observable collection of member distributed loads.</summary>
    public ObservableCollection<MemberDistributedLoad> MemberDistributedLoads { get; } = [];

    /// <summary>Gets the observable collection of member thermal loads.</summary>
    public ObservableCollection<MemberThermalLoad> MemberThermalLoads { get; } = [];

    /// <summary>Gets the observable collection of shell area pressure loads.</summary>
    public ObservableCollection<AreaPressureLoad> AreaPressureLoads { get; } = [];

    /// <summary>Gets the observable collection of load combinations.</summary>
    public ObservableCollection<LoadCombination> LoadCombinations { get; } = [];

    /// <summary>Gets the observable collection of rigid diaphragms.</summary>
    public ObservableCollection<RigidDiaphragm> RigidDiaphragms { get; } = [];

    /// <summary>
    /// Initializes a new empty <see cref="ObservableStructuralModel"/> and hooks collection change notifications.
    /// </summary>
    public ObservableStructuralModel()
    {
        HookCollection(Nodes);
        HookCollection(Materials);
        HookCollection(CrossSections);
        HookCollection(Members);
        HookCollection(Shells);
        HookCollection(Supports);
        HookCollection(LoadCases);
        HookCollection(NodalLoads);
        HookCollection(MemberPointLoads);
        HookCollection(MemberDistributedLoads);
        HookCollection(MemberThermalLoads);
        HookCollection(AreaPressureLoads);
        HookCollection(LoadCombinations);
        HookCollection(RigidDiaphragms);
    }

    /// <summary>
    /// Creates an <see cref="ObservableStructuralModel"/> populated from an immutable <see cref="StructuralModel"/>.
    /// </summary>
    public static ObservableStructuralModel FromSnapshot(StructuralModel snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var observable = new ObservableStructuralModel();
        observable.LoadSnapshot(snapshot);
        return observable;
    }

    /// <summary>
    /// Replaces all observable collections with the contents of <paramref name="snapshot"/>.
    /// </summary>
    public void LoadSnapshot(StructuralModel snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Metadata = snapshot.Metadata;

        ReplaceAll(Nodes, snapshot.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal));
        ReplaceAll(Materials, snapshot.Materials.Values.OrderBy(m => m.Id, StringComparer.Ordinal));
        ReplaceAll(CrossSections, snapshot.CrossSections.Values.OrderBy(s => s.Id, StringComparer.Ordinal));
        ReplaceAll(Members, snapshot.Members.Values.OrderBy(m => m.Id, StringComparer.Ordinal));
        ReplaceAll(Shells, snapshot.Shells.Values.OrderBy(s => s.Id, StringComparer.Ordinal));
        ReplaceAll(Supports, snapshot.Supports.Values.OrderBy(s => s.Id, StringComparer.Ordinal));
        ReplaceAll(LoadCases, snapshot.LoadCases.Values.OrderBy(c => c.Id, StringComparer.Ordinal));
        ReplaceAll(NodalLoads, snapshot.NodalLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal));
        ReplaceAll(MemberPointLoads, snapshot.MemberPointLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal));
        ReplaceAll(MemberDistributedLoads, snapshot.MemberDistributedLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal));
        ReplaceAll(MemberThermalLoads, snapshot.MemberThermalLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal));
        ReplaceAll(AreaPressureLoads, snapshot.AreaPressureLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal));
        ReplaceAll(LoadCombinations, snapshot.LoadCombinations.Values.OrderBy(c => c.Id, StringComparer.Ordinal));
        ReplaceAll(RigidDiaphragms, snapshot.RigidDiaphragms.Values.OrderBy(d => d.Id, StringComparer.Ordinal));
    }

    /// <summary>
    /// Materializes an immutable <see cref="StructuralModel"/> snapshot from the current observable state.
    /// </summary>
    public StructuralModel ToSnapshot() => new()
    {
        Metadata = Metadata,
        Nodes = Nodes.ToImmutableDictionary(n => n.Id, StringComparer.Ordinal),
        Materials = Materials.ToImmutableDictionary(m => m.Id, StringComparer.Ordinal),
        CrossSections = CrossSections.ToImmutableDictionary(s => s.Id, StringComparer.Ordinal),
        Members = Members.ToImmutableDictionary(m => m.Id, StringComparer.Ordinal),
        Shells = Shells.ToImmutableDictionary(s => s.Id, StringComparer.Ordinal),
        Supports = Supports.ToImmutableDictionary(s => s.Id, StringComparer.Ordinal),
        LoadCases = LoadCases.ToImmutableDictionary(c => c.Id, StringComparer.Ordinal),
        NodalLoads = NodalLoads.ToImmutableDictionary(l => l.Id, StringComparer.Ordinal),
        MemberPointLoads = MemberPointLoads.ToImmutableDictionary(l => l.Id, StringComparer.Ordinal),
        MemberDistributedLoads = MemberDistributedLoads.ToImmutableDictionary(l => l.Id, StringComparer.Ordinal),
        MemberThermalLoads = MemberThermalLoads.ToImmutableDictionary(l => l.Id, StringComparer.Ordinal),
        AreaPressureLoads = AreaPressureLoads.ToImmutableDictionary(l => l.Id, StringComparer.Ordinal),
        LoadCombinations = LoadCombinations.ToImmutableDictionary(c => c.Id, StringComparer.Ordinal),
        RigidDiaphragms = RigidDiaphragms.ToImmutableDictionary(d => d.Id, StringComparer.Ordinal),
    };

    private void HookCollection<T>(ObservableCollection<T> collection) =>
        collection.CollectionChanged += OnCollectionChanged;

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        ModelChanged?.Invoke(this, EventArgs.Empty);

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private static void ReplaceAll<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (T item in items)
        {
            target.Add(item);
        }
    }
}
