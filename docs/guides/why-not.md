# '하지 않는 이유' 콘텐츠와 근거 (F-27)

설정 > 도움말(S-13, 화면 ID S-16)의 Expander 4행이 보여 주는 내용의 근거 자료다. 배경은 [optimization-techniques.md 5.3절](../research/optimization-techniques.md), 화면은 [ui-ux.md S-16](../design/ui-ux.md)이다. 문구는 `src/Nimbus.Ui/Resources/Strings*.resx`의 `Help_<항목>_*` 키(ko/en 짝)에 있고, 근거 URL은 `ShellViewModel`의 `HelpTopics`에 있다.

## 항목별 근거

| 항목 | 한 줄 결론 | 대신 이 제품이 하는 것(이동 페이지) | 근거 URL | 확인일 |
|---|---|---|---|---|
| 레지스트리 정리 (T-2.5) | 효과가 측정되지 않고, 잘못 지우면 고장 날 수 있다 | 시작 프로그램 (`PageId.Startup`) | https://support.microsoft.com/en-au/topic/microsoft-support-policy-for-the-use-of-registry-cleaning-utilities-0485f4df-9520-3691-2461-7b0fd54e8b3a — Microsoft 지원 정책: 레지스트리 정리 도구를 지원하지 않는다 | 2026-12-14 |
| 메모리(RAM) 정리 (T-2.9) | 숫자만 좋아 보이고 실제로는 더 느려질 수 있다 | 홈의 메모리 상태 (`PageId.Home`) | https://learn.microsoft.com/en-us/sysinternals/downloads/rammap — RAMMap: Windows가 파일 데이터를 RAM에 캐시(standby 목록)로 두는 방식을 확인하는 Sysinternals 도구 문서 | 2026-12-14 |
| Prefetch 삭제·SysMain 끄기 (T-2.19) | Windows가 스스로 관리한다 | 공간 정리 (`PageId.Cleanup`) | https://learn.microsoft.com/en-us/answers/questions/2432551/can-i-delete-the-data-in-the-prefetch-folder — Microsoft Q&A: Prefetch 폴더는 자동으로 관리되므로 비울 필요가 없다 | 2026-12-14 |
| 인터넷 가속(TCP 트윅, T-2.18) | 최신 Windows의 자동 조정과 충돌할 수 있다 | 성능 설정 (`PageId.Performance`) | https://learn.microsoft.com/en-us/archive/blogs/netgeeks/a-word-about-autotuninglevel-tcp-receive-auto-tuning-level-explained — Microsoft Learn 보관 블로그: 수신 창 자동 조정(기본 normal)이 연결마다 창 크기를 협상한다 | 2026-12-14 |

## 확인 방법과 한계

- 확인일 2026-12-14에 웹 검색으로 URL을 찾고 각 URL이 응답(HTTP 200)하는지 확인했다. RAMMap·TCP 자동 조정 문서는 본문을 직접 읽었다.
- 레지스트리 지원 정책은 이전 주소(`support.microsoft.com/kb/2563254`)가 일반 도움말 페이지로 넘어가므로 검색에서 확인한 현재 주소를 쓴다. 본문은 검색 결과 요약으로만 확인했다.
- Prefetch는 Microsoft 공식 문서가 아니라 Microsoft Q&A(커뮤니티 답변)이다. 공식 문서가 확인되면 교체한다.
- 메모리 항목의 '실제로는 더 느려질 수 있다'는 RAMMap 문서 자체가 아니라 optimization-techniques.md 5.3절의 판단이다. RAMMap은 Windows가 RAM을 캐시로 쓰는 구조를 확인하는 도구 문서로만 인용한다.
- 화면 문구에는 '문제 n건', 위험·공포 표현 같은 금지 표현을 쓰지 않는다(`UiStaticCheckTests`가 검사).
