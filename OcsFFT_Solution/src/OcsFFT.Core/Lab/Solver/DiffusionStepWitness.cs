using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiffusionStepWitness
    {
        public ComponentInstanceId Owner { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double StartVoltage { get; }
        public double EndVoltage { get; }
        public double ChargeChangeCoulombs { get; }
        public double CompanionTransportCoulombs { get; }
        public double ChargeEquationResidualCoulombs { get; }
        public double ElectricalEnergyChangeJoules { get; }
        public double StorageEndpointWorkJoules { get; }
        public double StorageQuadratureDefectJoules { get; }
        public double ExpectedConvexDefectJoules { get; }
        public double DefectIdentityResidualJoules { get; }
        public double ConductionWorkJoules { get; }
        public double TotalTerminalWorkJoules { get; }
        public double MobileChargeChangeCoulombs { get; }
        public double BackgroundChargeChangeCoulombs { get; }
        private DiffusionStepWitness(ComponentInstanceId owner,PartValue value,TransientResult before,TransientResult after,IList<LabElement> elements,IList<DiodeElement> diodes)
        {
            var a=DiffusionChargeEvidence.Create(owner,value,before,elements,diodes);
            var b=DiffusionChargeEvidence.Create(owner,value,after,elements,diodes);
            if(after.Method!=IntegrationMethod.BackwardEuler||after.LastStepWork==null||after.LastStepWork.Method!=IntegrationMethod.BackwardEuler
                ||after.LastStepWork.StartSeconds!=a.PhysicalSeconds||after.LastStepWork.EndSeconds!=b.PhysicalSeconds
                ||b.PhysicalSeconds<=a.PhysicalSeconds||after.LastStepWork.StartsAtAcceptedLawBoundary)
                throw new ArgumentException("PN charge witness needs exactly one accepted unchanged-law BE interval, not a sparse publication gap.");
            if(!b.StorageAmps.HasValue||!b.TerminalAmps.HasValue||!ReferenceEquals(a.Law,b.Law))
                throw new ArgumentException("PN charge witness requires one identical compiled law and determined endpoint displacement current.");
            var id=JunctionStorageNetwork.Primitive(owner);
            TransientBranchWork storageWork=null,conductionWork=null;
            foreach(var row in after.LastStepWork.Branches)
            {
                if(row.Owner==id)
                {
                    if(storageWork!=null) throw new ArgumentException("Duplicate intrinsic storage work row.");
                    storageWork=row;
                }
                if(row.Owner==owner)
                {
                    if(conductionWork!=null) throw new ArgumentException("Duplicate PN conduction work row.");
                    conductionWork=row;
                }
            }
            if(storageWork==null||conductionWork==null||!storageWork.IsStorage||storageWork.Kind!=ElementKind.Capacitor||!conductionWork.IsDiode
                ||storageWork.BranchRepresentationChanged||conductionWork.BranchRepresentationChanged||!storageWork.AbsorbedWorkJoules.HasValue
                ||!conductionWork.AbsorbedWorkJoules.HasValue||!storageWork.StorageQuadratureDefectJoules.HasValue)
                throw new ArgumentException("PN step work inventory is incomplete, changed or unavailable.");
            Owner=owner; StartSeconds=a.PhysicalSeconds; EndSeconds=b.PhysicalSeconds; StartVoltage=a.Voltage; EndVoltage=b.Voltage;
            double dt=EndSeconds-StartSeconds;
            ChargeChangeCoulombs=b.ZeroReferencedCoulombs-a.ZeroReferencedCoulombs;
            CompanionTransportCoulombs=b.StorageAmps.Value*dt;
            ChargeEquationResidualCoulombs=CompanionTransportCoulombs-ChargeChangeCoulombs;
            MobileChargeChangeCoulombs=b.MobileCarrierCoulombs-a.MobileCarrierCoulombs;
            BackgroundChargeChangeCoulombs=b.Law.Model.BaseCapacitance.Typ*(EndVoltage-StartVoltage);
            ElectricalEnergyChangeJoules=b.ConstitutiveElectricalJoules-a.ConstitutiveElectricalJoules;
            StorageEndpointWorkJoules=storageWork.AbsorbedWorkJoules.Value;
            StorageQuadratureDefectJoules=StorageEndpointWorkJoules-ElectricalEnergyChangeJoules;
            ExpectedConvexDefectJoules=EndVoltage*ChargeChangeCoulombs-ElectricalEnergyChangeJoules;
            DefectIdentityResidualJoules=StorageQuadratureDefectJoules-ExpectedConvexDefectJoules;
            ConductionWorkJoules=conductionWork.AbsorbedWorkJoules.Value;
            TotalTerminalWorkJoules=ConductionWorkJoules+StorageEndpointWorkJoules;
            foreach(double x in new[]{dt,ChargeChangeCoulombs,CompanionTransportCoulombs,ChargeEquationResidualCoulombs,
                MobileChargeChangeCoulombs,BackgroundChargeChangeCoulombs,ElectricalEnergyChangeJoules,StorageEndpointWorkJoules,
                StorageQuadratureDefectJoules,ExpectedConvexDefectJoules,DefectIdentityResidualJoules,ConductionWorkJoules,TotalTerminalWorkJoules})
                if(!double.IsFinite(x)) throw new ArgumentException("PN one-step witness arithmetic overflow.");
            double workScale=Math.Max(Math.Abs(StorageEndpointWorkJoules),Math.Abs(ElectricalEnergyChangeJoules));
            if(ExpectedConvexDefectJoules< -1e-12*workScale-1e-30)
                throw new ArgumentException("Monotone PN charge law produced an inconsistent negative BE convex storage defect.");
        }
        public static DiffusionStepWitness Create(ComponentInstanceId owner,PartValue value,TransientResult before,TransientResult after,IList<LabElement> elements,IList<DiodeElement> diodes)
        {
            return new DiffusionStepWitness(owner,value,before,after,elements,diodes);
        }
        public string Describe()
        {
            var text=new StringBuilder("ONE ORIGINAL ACCEPTED PN CHARGE STEP\n");
            text.Append(Owner).Append(" · ").Append(N(StartSeconds)).Append(" → ").Append(N(EndSeconds)).AppendLine(" s; backward Euler");
            text.Append("V: ").Append(N(StartVoltage)).Append(" → ").Append(N(EndVoltage)).AppendLine(" V");
            text.Append("Exact delta Q=").Append(N(ChargeChangeCoulombs)).Append(" C; companion I*dt=").Append(N(CompanionTransportCoulombs)).AppendLine(" C");
            text.Append("Charge-equation residual=").Append(N(ChargeEquationResidualCoulombs)).AppendLine(" C");
            text.Append("Mobile charge change=").Append(N(MobileChargeChangeCoulombs)).Append(" C; background change=").Append(N(BackgroundChargeChangeCoulombs)).AppendLine(" C");
            text.Append("Electrical storage change=").Append(N(ElectricalEnergyChangeJoules)).Append(" J; right-endpoint storage work=").Append(N(StorageEndpointWorkJoules)).AppendLine(" J");
            text.Append("Storage numerical defect=").Append(N(StorageQuadratureDefectJoules)).Append(" J; constitutive convex defect=").Append(N(ExpectedConvexDefectJoules)).AppendLine(" J");
            text.Append("Defect identity residual=").Append(N(DefectIdentityResidualJoules)).AppendLine(" J");
            text.Append("Conduction work=").Append(N(ConductionWorkJoules)).Append(" J; total terminal work=").Append(N(TotalTerminalWorkJoules)).AppendLine(" J");
            text.AppendLine("The BE convex defect is numerical integration work, not physical recovery loss or junction heat. Conduction work is electrical terminal dissipation in this fixed-temperature equivalent, not a solved thermal trajectory. An equation residual is a diagnostic, not a benchmark pass certificate.");
            return text.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
