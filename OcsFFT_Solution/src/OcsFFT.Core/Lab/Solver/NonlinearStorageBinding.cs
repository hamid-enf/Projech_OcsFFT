using System;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class NonlinearStorageBinding
    {
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public ParameterSpec Nominal { get; }
        public NonlinearStorageModel Model { get; }
        public NonlinearStorageBinding(ComponentInstanceId owner,ComponentInstanceId primitive,ParameterSpec nominal,NonlinearStorageModel model)
        {
            if(owner.IsEmpty||primitive.IsEmpty||nominal==null||model==null||nominal.Min<=0||!double.IsFinite(nominal.Min)||!double.IsFinite(nominal.Typ)||!double.IsFinite(nominal.Max)||nominal.Min>nominal.Typ||nominal.Typ>nominal.Max
                ||nominal.Unit!=(model.Kind==ElementKind.Capacitor?"F":"H")) throw new ArgumentException("Invalid nonlinear storage binding.");
            Owner=owner; Primitive=primitive; Nominal=nominal; Model=model;
        }
    }
}
