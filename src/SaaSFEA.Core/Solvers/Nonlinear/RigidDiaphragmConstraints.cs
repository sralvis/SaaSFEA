using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;

namespace SaaSFEA.Core.Solvers.Nonlinear;

/// <summary>
/// Represents a single linear master-slave kinematic mapping entry from one full-model global DOF
/// to up to two reduced free DOFs: <c>u_full = C0 * u_red[Idx0] + C1 * u_red[Idx1]</c>.
/// </summary>
public readonly struct DofConstraintMapping
{
    /// <summary>Gets the number of active reduced-DOF terms (0 = restrained/inactive, 1 = direct or pure rotation, 2 = rigid diaphragm translation).</summary>
    public int TermCount { get; }

    /// <summary>Gets the first reduced DOF index (valid when <see cref="TermCount"/> &gt;= 1).</summary>
    public int ReducedIndex0 { get; }

    /// <summary>Gets the first kinematic coefficient (valid when <see cref="TermCount"/> &gt;= 1).</summary>
    public double Coefficient0 { get; }

    /// <summary>Gets the second reduced DOF index (valid when <see cref="TermCount"/> == 2).</summary>
    public int ReducedIndex1 { get; }

    /// <summary>Gets the second kinematic coefficient (valid when <see cref="TermCount"/> == 2).</summary>
    public double Coefficient1 { get; }

    /// <summary>Gets an empty mapping representing a rigidly restrained or inactive DOF.</summary>
    public static DofConstraintMapping Restrained => default;

    /// <summary>Creates a 1-term mapping <c>u_full = coeff * u_red[idx]</c>.</summary>
    public static DofConstraintMapping Single(int reducedIndex, double coefficient = 1.0) =>
        new(1, reducedIndex, coefficient, -1, 0.0);

    /// <summary>Creates a 2-term mapping <c>u_full = c0 * u_red[idx0] + c1 * u_red[idx1]</c>.</summary>
    public static DofConstraintMapping Pair(int idx0, double c0, int idx1, double c1) =>
        new(2, idx0, c0, idx1, c1);

    private DofConstraintMapping(int termCount, int idx0, double c0, int idx1, double c1)
    {
        TermCount = termCount;
        ReducedIndex0 = idx0;
        Coefficient0 = c0;
        ReducedIndex1 = idx1;
        Coefficient1 = c1;
    }
}

/// <summary>
/// Builds and applies exact master-slave kinematic transformation matrices (<c>T_D</c>)
/// for <see cref="RigidDiaphragm"/> constraints, eliminating slave in-plane DOFs without penalty
/// stiffnesses and preserving symmetry and exact conditioning of the reduced global stiffness matrix
/// <c>K_red = T_D^T * K * T_D</c>.
/// </summary>
public sealed class RigidDiaphragmConstraintMap
{
    private readonly DofConstraintMapping[] _fullToReduced;

    /// <summary>Gets the reduced free-DOF map after eliminating constrained slave DOFs.</summary>
    public DofMap ReducedDofMap { get; }

    /// <summary>Gets the number of reduced free DOFs.</summary>
    public int ReducedDofCount => ReducedDofMap.Count;

    /// <summary>Gets the total number of full-model DOFs (<c>6 * nodeCount</c>).</summary>
    public int FullDofCount => _fullToReduced.Length;

    /// <summary>Gets the number of slave DOFs eliminated by rigid diaphragm constraints.</summary>
    public int EliminatedSlaveDofCount { get; }

    private RigidDiaphragmConstraintMap(
        DofMap reducedDofMap,
        DofConstraintMapping[] fullToReduced,
        int eliminatedSlaveDofCount)
    {
        ReducedDofMap = reducedDofMap;
        _fullToReduced = fullToReduced;
        EliminatedSlaveDofCount = eliminatedSlaveDofCount;
    }

    /// <summary>
    /// Gets the kinematic mapping for full global DOF <paramref name="fullDofIndex"/> (<c>nodeIndex * 6 + dof</c>).
    /// </summary>
    public DofConstraintMapping this[int fullDofIndex] => _fullToReduced[fullDofIndex];

    /// <summary>
    /// Constructs a <see cref="RigidDiaphragmConstraintMap"/> from the ordered node list, active free-DOF flags,
    /// and rigid diaphragms in <paramref name="model"/>.
    /// </summary>
    /// <param name="model">Canonical structural model.</param>
    /// <param name="orderedNodes">Nodes in deterministic solver order.</param>
    /// <param name="nodeIndexLookup">Map from node ID to index in <paramref name="orderedNodes"/>.</param>
    /// <param name="isDofActive">Boolean array of length <c>6 * orderedNodes.Count</c> indicating unrestrained active DOFs.</param>
    /// <param name="enableDiaphragms">Whether to apply <see cref="StructuralModel.RigidDiaphragms"/>.</param>
    /// <param name="dimension">Active analysis dimension.</param>
    public static RigidDiaphragmConstraintMap Build(
        StructuralModel model,
        IReadOnlyList<StructuralNode> orderedNodes,
        IReadOnlyDictionary<string, int> nodeIndexLookup,
        bool[] isDofActive,
        bool enableDiaphragms,
        AnalysisDimension dimension)
    {
        int fullCount = orderedNodes.Count * 6;
        var slaveRule = new Dictionary<int, (int MasterNodeIndex, DiaphragmPlane Plane, StructuralDof Dof, double LeverArm)>();

        if (enableDiaphragms && model.RigidDiaphragms.Count > 0)
        {
            foreach (RigidDiaphragm diaphragm in model.RigidDiaphragms.Values.OrderBy(d => d.Id, StringComparer.Ordinal))
            {
                if (dimension == AnalysisDimension.PlaneXY2D && diaphragm.Plane != DiaphragmPlane.XY)
                {
                    continue;
                }

                StructuralNode master = model.Nodes[diaphragm.MasterNodeId];
                int masterIdx = nodeIndexLookup[master.Id];

                foreach (string slaveId in diaphragm.SlaveNodeIds)
                {
                    StructuralNode slave = model.Nodes[slaveId];
                    int slaveIdx = nodeIndexLookup[slaveId];
                    double dx = slave.X.Meters - master.X.Meters;
                    double dy = slave.Y.Meters - master.Y.Meters;
                    double dz = slave.Z.Meters - master.Z.Meters;

                    switch (diaphragm.Plane)
                    {
                        case DiaphragmPlane.XZ:
                            // u_x,S = u_x,M + dz * Ry_M
                            // u_z,S = u_z,M - dx * Ry_M
                            // Ry_S  = Ry_M
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Dx, masterIdx, DiaphragmPlane.XZ, StructuralDof.Dx, +dz);
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Dz, masterIdx, DiaphragmPlane.XZ, StructuralDof.Dz, -dx);
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Ry, masterIdx, DiaphragmPlane.XZ, StructuralDof.Ry, 0.0);
                            break;

                        case DiaphragmPlane.XY:
                            // u_x,S = u_x,M - dy * Rz_M
                            // u_y,S = u_y,M + dx * Rz_M
                            // Rz_S  = Rz_M
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Dx, masterIdx, DiaphragmPlane.XY, StructuralDof.Dx, -dy);
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Dy, masterIdx, DiaphragmPlane.XY, StructuralDof.Dy, +dx);
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Rz, masterIdx, DiaphragmPlane.XY, StructuralDof.Rz, 0.0);
                            break;

                        case DiaphragmPlane.YZ:
                            // u_y,S = u_y,M - dz * Rx_M
                            // u_z,S = u_z,M + dy * Rx_M
                            // Rx_S  = Rx_M
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Dy, masterIdx, DiaphragmPlane.YZ, StructuralDof.Dy, -dz);
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Dz, masterIdx, DiaphragmPlane.YZ, StructuralDof.Dz, +dy);
                            TryRegisterSlave(slaveRule, isDofActive, (slaveIdx * 6) + (int)StructuralDof.Rx, masterIdx, DiaphragmPlane.YZ, StructuralDof.Rx, 0.0);
                            break;
                    }
                }
            }
        }

        // Assign reduced DOF indices to all active DOFs that are NOT eliminated slave DOFs.
        var descriptors = new List<DofDescriptor>(fullCount);
        var fullToReducedIdx = new int[fullCount];
        Array.Fill(fullToReducedIdx, -1);

        for (int ni = 0; ni < orderedNodes.Count; ni++)
        {
            string nodeId = orderedNodes[ni].Id;
            for (int d = 0; d < 6; d++)
            {
                int fullIdx = (ni * 6) + d;
                if (!isDofActive[fullIdx] || slaveRule.ContainsKey(fullIdx))
                {
                    continue;
                }

                int redIdx = descriptors.Count;
                descriptors.Add(new DofDescriptor(nodeId, (StructuralDof)d, redIdx));
                fullToReducedIdx[fullIdx] = redIdx;
            }
        }

        // Build final full -> reduced mapping array.
        var mappings = new DofConstraintMapping[fullCount];
        int eliminatedCount = 0;

        for (int fullIdx = 0; fullIdx < fullCount; fullIdx++)
        {
            if (fullToReducedIdx[fullIdx] >= 0)
            {
                mappings[fullIdx] = DofConstraintMapping.Single(fullToReducedIdx[fullIdx], 1.0);
            }
            else if (slaveRule.TryGetValue(fullIdx, out var rule))
            {
                eliminatedCount++;
                StructuralDof rotDof = rule.Plane switch
                {
                    DiaphragmPlane.XZ => StructuralDof.Ry,
                    DiaphragmPlane.XY => StructuralDof.Rz,
                    DiaphragmPlane.YZ => StructuralDof.Rx,
                    _ => StructuralDof.Ry,
                };

                if (rule.Dof == rotDof)
                {
                    int masterRotRed = fullToReducedIdx[(rule.MasterNodeIndex * 6) + (int)rotDof];
                    mappings[fullIdx] = masterRotRed >= 0
                        ? DofConstraintMapping.Single(masterRotRed, 1.0)
                        : DofConstraintMapping.Restrained;
                }
                else
                {
                    int masterTransRed = fullToReducedIdx[(rule.MasterNodeIndex * 6) + (int)rule.Dof];
                    int masterRotRed = fullToReducedIdx[(rule.MasterNodeIndex * 6) + (int)rotDof];
                    double lever = rule.LeverArm;

                    if (masterTransRed >= 0 && masterRotRed >= 0 && lever != 0.0)
                    {
                        mappings[fullIdx] = DofConstraintMapping.Pair(masterTransRed, 1.0, masterRotRed, lever);
                    }
                    else if (masterTransRed >= 0)
                    {
                        mappings[fullIdx] = DofConstraintMapping.Single(masterTransRed, 1.0);
                    }
                    else if (masterRotRed >= 0 && lever != 0.0)
                    {
                        mappings[fullIdx] = DofConstraintMapping.Single(masterRotRed, lever);
                    }
                    else
                    {
                        mappings[fullIdx] = DofConstraintMapping.Restrained;
                    }
                }
            }
            else
            {
                mappings[fullIdx] = DofConstraintMapping.Restrained;
            }
        }

        return new RigidDiaphragmConstraintMap(new DofMap(descriptors), mappings, eliminatedCount);
    }

    private static void TryRegisterSlave(
        Dictionary<int, (int MasterNodeIndex, DiaphragmPlane Plane, StructuralDof Dof, double LeverArm)> slaveRule,
        bool[] isDofActive,
        int slaveFullIdx,
        int masterNodeIndex,
        DiaphragmPlane plane,
        StructuralDof dof,
        double leverArm)
    {
        if (isDofActive[slaveFullIdx])
        {
            slaveRule[slaveFullIdx] = (masterNodeIndex, plane, dof, leverArm);
        }
    }

    /// <summary>
    /// Assembles a dense symmetric element stiffness matrix <paramref name="kElem"/> (<c>n x n</c>, row-major)
    /// into the reduced global matrix builder via <c>K_red += T_D^T * K_elem * T_D</c>.
    /// </summary>
    public void AssembleElementStiffness(
        CooMatrixBuilder coo,
        ReadOnlySpan<int> elemFullDofIndices,
        ReadOnlySpan<double> kElem)
    {
        int n = elemFullDofIndices.Length;
        for (int i = 0; i < n; i++)
        {
            int fullI = elemFullDofIndices[i];
            if (fullI < 0) continue;
            DofConstraintMapping mi = _fullToReduced[fullI];
            if (mi.TermCount == 0) continue;

            int rowOffset = i * n;
            for (int j = 0; j < n; j++)
            {
                double kij = kElem[rowOffset + j];
                if (kij == 0.0) continue;

                int fullJ = elemFullDofIndices[j];
                if (fullJ < 0) continue;
                DofConstraintMapping mj = _fullToReduced[fullJ];
                if (mj.TermCount == 0) continue;

                coo.Add(mi.ReducedIndex0, mj.ReducedIndex0, mi.Coefficient0 * mj.Coefficient0 * kij);
                if (mj.TermCount == 2)
                {
                    coo.Add(mi.ReducedIndex0, mj.ReducedIndex1, mi.Coefficient0 * mj.Coefficient1 * kij);
                }

                if (mi.TermCount == 2)
                {
                    coo.Add(mi.ReducedIndex1, mj.ReducedIndex0, mi.Coefficient1 * mj.Coefficient0 * kij);
                    if (mj.TermCount == 2)
                    {
                        coo.Add(mi.ReducedIndex1, mj.ReducedIndex1, mi.Coefficient1 * mj.Coefficient1 * kij);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Assembles a diagonal spring stiffness <paramref name="stiffness"/> at <paramref name="fullDofIndex"/>
    /// into the reduced global matrix via <c>T_D^T * (k_s * e * e^T) * T_D</c>.
    /// </summary>
    public void AssembleDiagonalSpring(CooMatrixBuilder coo, int fullDofIndex, double stiffness)
    {
        if (stiffness == 0.0 || fullDofIndex < 0) return;
        DofConstraintMapping m = _fullToReduced[fullDofIndex];
        if (m.TermCount == 0) return;

        coo.Add(m.ReducedIndex0, m.ReducedIndex0, m.Coefficient0 * m.Coefficient0 * stiffness);
        if (m.TermCount == 2)
        {
            double cross = m.Coefficient0 * m.Coefficient1 * stiffness;
            coo.Add(m.ReducedIndex0, m.ReducedIndex1, cross);
            coo.Add(m.ReducedIndex1, m.ReducedIndex0, cross);
            coo.Add(m.ReducedIndex1, m.ReducedIndex1, m.Coefficient1 * m.Coefficient1 * stiffness);
        }
    }

    /// <summary>
    /// Accumulates a global nodal force <paramref name="force"/> at <paramref name="fullDofIndex"/>
    /// into the reduced right-hand-side vector via <c>F_red += T_D^T * F</c>.
    /// </summary>
    public void AccumulateRhs(Span<double> reducedRhs, int fullDofIndex, double force)
    {
        if (force == 0.0 || fullDofIndex < 0) return;
        DofConstraintMapping m = _fullToReduced[fullDofIndex];
        if (m.TermCount == 0) return;

        reducedRhs[m.ReducedIndex0] += m.Coefficient0 * force;
        if (m.TermCount == 2)
        {
            reducedRhs[m.ReducedIndex1] += m.Coefficient1 * force;
        }
    }

    /// <summary>
    /// Expands a reduced displacement vector <paramref name="reducedDisp"/> back to the full
    /// <c>6 * nodeCount</c> global displacement vector via <c>d_full = T_D * d_red</c>.
    /// </summary>
    public void ExpandDisplacements(ReadOnlySpan<double> reducedDisp, Span<double> fullDisp)
    {
        fullDisp.Clear();
        for (int i = 0; i < _fullToReduced.Length; i++)
        {
            DofConstraintMapping m = _fullToReduced[i];
            if (m.TermCount == 1)
            {
                fullDisp[i] = m.Coefficient0 * reducedDisp[m.ReducedIndex0];
            }
            else if (m.TermCount == 2)
            {
                fullDisp[i] = (m.Coefficient0 * reducedDisp[m.ReducedIndex0]) +
                              (m.Coefficient1 * reducedDisp[m.ReducedIndex1]);
            }
        }
    }
}
