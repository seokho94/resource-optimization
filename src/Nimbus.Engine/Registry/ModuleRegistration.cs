using Nimbus.Engine.Abstractions;

namespace Nimbus.Engine.Registry;

/// <summary>소스 생성기가 만든 모듈 한 건. 팩터리는 리플렉션 없이 `new T()`를 호출한다.</summary>
public sealed record ModuleRegistration(ModuleDescriptor Descriptor, Func<IOptimizationModule> Factory)
{
    /// <summary>모듈을 만들고 클래스가 돌려주는 기술자가 [Module] 특성과 같은지 확인한다.</summary>
    public IOptimizationModule Create()
    {
        var module = Factory();
        if (module.Descriptor != Descriptor)
        {
            throw new InvalidOperationException(
                $"모듈 {Descriptor.Id}의 Descriptor 속성이 [Module] 특성과 다르다.");
        }
        return module;
    }
}
