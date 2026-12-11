엔진 계약·모델·트랜잭션(Abstractions, Model, Recovery, Transactions).
Storage·Platform.Windows가 Engine을 참조하지 않고도 쓰도록 Nimbus.Core에 둔다(architecture.md 8장 참조 규칙).
네임스페이스는 기존 Nimbus.Engine.*를 유지해 사용처를 바꾸지 않는다. 모듈 레지스트리·안전 장치(Registry, Safety)는 Nimbus.Engine에 남는다.
