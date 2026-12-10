using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;

// 모듈 카탈로그(소스 생성기 산출물)는 모듈 어셈블리가 구현되면 여기에 인자로 추가한다.
// 등록은 컴파일 시점에 끝나므로 상승 프로세스는 리플렉션으로 모듈을 찾지 않는다(AD-2).
var registry = ModuleRegistry.Create(HostKind.Elevated);
return registry.Modules.Count >= 0 ? 0 : 1;
