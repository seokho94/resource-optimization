# 국내 금융·보안 에이전트 상위 30개 조사

- 작업: RO-73 (상위: RO-49, 선행: RO-72 설명 DB 스키마)
- 산출물: `data/definitions/descriptions.json`의 `security.*` 30개 항목(ko/en 설명, 권장 동작, 출처 URL, 확인 날짜)
- 확인 날짜: 2026-12-11

## 1. 조사 방법

- 웹 검색으로 국내 은행(하나·우리·SC제일)의 '보안프로그램 설치 안내' 페이지와 벤더 페이지(안랩·잉카인터넷·라온시큐어)를 찾고, 페이지에 나온 제품명·게시자·용도를 항목으로 옮겼다.
- '상위 30개'의 기준은 은행 설치 안내 페이지에 공통으로 나오는 정도와 시작 프로그램·서비스로 상주하는 흔한 정도다. 점유율 통계는 찾지 못해 순위는 매기지 않았다.
- 출처 URL은 해당 제품이 나온 안내 페이지다. 한 페이지가 여러 항목의 근거인 경우가 많다.
- 설명 문장은 출처의 용도 설명을 짧게 다시 쓴 것이며, 문장을 그대로 옮기지 않았다.

## 2. 항목 표

실행 파일 열의 '확인'은 검색 결과에서 파일명이 나온 것, '추정'은 제품명으로 짐작한 파일명이다(3장 참고). 은행 안내 페이지는 실행 파일명을 적지 않는다.

| # | 이름 | 게시자 | 실행 파일 | 용도 | 시작 프로그램 비활성화 영향 | 출처 / 확인일 |
|---|---|---|---|---|---|---|
| 1 | TouchEn nxKey (키보드 보안) | 라온시큐어 | `TouchEn_nxKey_32bit.exe` (확인) | 은행·증권 사이트에서 키보드 입력(비밀번호·계좌번호)이 해킹 도구에 새지 않게 암호화하는 키보드 보안 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [우리은행 TouchEn Key 안내](https://spot.wooribank.com/pot/Dream?withyou=CQSCT0018) / 2026-12-11 |
| 2 | TouchEn Key (E2E 키보드 보안) | 라온시큐어 | `TouchEnKey.exe` (추정) | 키 입력을 종단 간 암호화하는 키보드 보안 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 3 | CrossEX (웹 보안 모듈) | 라온시큐어 | `CrossEXService.exe` (추정) | 금융 사이트의 키보드 보안 같은 보안 모듈과 브라우저를 연결하는 로컬 서비스 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [라온시큐어 PC 보안 브로슈어](https://raonsecure.com/common/ko/downfile/RAON_Brochure_Kor_v.1.5_Spread_20230327(PC).pdf) / 2026-12-11 |
| 4 | KSCertRelayNX (인증서 복사) | 라온시큐어 | `KSCertRelayNX.exe` (추정) | PC와 휴대폰 사이에서 공동인증서를 옮길 때 쓰는 구성 요소 | 끄기 권장(필요할 때만 실행) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 5 | AhnLab Safe Transaction | 안랩 | `StSess.exe` (확인) | 금융 거래 중 악성코드와 원격 접속 프로그램을 차단하는 안랩의 보안 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [안랩 ASTx 시작 유형 안내](https://ask.ahnlab.com/hc/ko/articles/48420503668505) / 2026-12-11 |
| 6 | 안랩 V3 (백신) | 안랩 | `ASDSvc.exe, ASDWsc.exe` (확인) | 컴퓨터를 실시간으로 검사하는 안랩 백신 구성 요소 | 켜 두기 권장 | [안랩 ASTx 시작 유형 안내](https://ask.ahnlab.com/hc/ko/articles/48420503668505) / 2026-12-11 |
| 7 | AhnLab Online Security | 안랩 | `AosMgr.exe` (추정) | 개인 방화벽과 실시간 해킹 차단을 맡는 안랩 프로그램으로 은행 사이트가 설치를 요구합니다. 은행 이용 때만 필요합니다. | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [우리은행 보안프로그램 안내](https://spot.wooribank.com/pot/Dream?withyou=CQSCT0089) / 2026-12-11 |
| 8 | nProtect KeyCrypt Manager 서비스 | 잉카인터넷 | `npkcmsvc.exe` (확인) | nProtect 키보드 암호화를 관리하는 서비스 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [잉카인터넷 nProtect Online Security](https://inca.co.kr/en/products/nprotect/online-security) / 2026-12-11 |
| 9 | nProtect Online Security | 잉카인터넷 | `nosstarter.exe` (추정) | 키보드 보안, 악성코드 탐지, 네트워크 보호를 하는 통합 온라인 보안 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [잉카인터넷 nProtect Online Security](https://inca.co.kr/en/products/nprotect/online-security) / 2026-12-11 |
| 10 | nProtect Netizen | 잉카인터넷 | `nnsstarter.exe` (추정) | 개인 방화벽과 실시간 해킹 차단을 하는 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [우리은행 보안프로그램 안내](https://spot.wooribank.com/pot/Dream?withyou=CQSCT0089) / 2026-12-11 |
| 11 | WIZVERA Delfino G3 (공동인증서) | 위즈베라 | `DelfinoG3.exe` (추정) | 공동인증서로 전자서명을 하는 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 12 | Veraport (통합 설치 관리) | 위즈베라 | `Veraport20.exe` (추정) | 인터넷뱅킹 보안 프로그램을 한꺼번에 설치·관리하는 프로그램 | 끄기 권장(필요할 때만 실행) | [우리은행 보안프로그램 안내](https://spot.wooribank.com/pot/Dream?withyou=CQSCT0089) / 2026-12-11 |
| 13 | XecureWeb (전자서명) | 소프트포럼 | `XecureWeb.exe` (추정) | 공동인증서 전자서명을 지원하는 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [우리은행 보안프로그램 안내](https://spot.wooribank.com/pot/Dream?withyou=CQSCT0089) / 2026-12-11 |
| 14 | INISAFE CrossWeb (인증서 보안) | 이니텍 | `INISAFECrossWebEX.exe` (추정) | 사용자 인증서를 제출하고 검증하는 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [SC제일은행 인증서 보안 프로그램](https://www.standardchartered.co.kr/np/kr/cms/cm/cc/PcsecurityProgram9.jsp) / 2026-12-11 |
| 15 | INISAFE Nexess (웹 보안) | 이니텍 | `INISAFENexess.exe` (추정) | 구간 암호화와 인증을 맡는 웹 보안 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [SC제일은행 인증서 보안 프로그램](https://www.standardchartered.co.kr/np/kr/cms/cm/cc/PcsecurityProgram9.jsp) / 2026-12-11 |
| 16 | IPinside LWS (PC 정보 확인) | 인터젠 | `IPinsideLWS.exe` (추정) | 전자금융 사기 예방을 위해 접속 IP와 PC 정보를 확인하는 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 17 | ePageSAFER (출력물 위변조 방지) | 마크애니 | `ePageSAFER.exe` (추정) | 출력물 위변조를 막는 프로그램 | 끄기 권장(필요할 때만 실행) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 18 | Softcamp 웹 표준 보안 패키지 | 소프트캠프 | `SCWSSP.exe` (추정) | hosts 파일 변조와 악성코드 설치를 막는 개인 방화벽·백신 연동 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 19 | COOCON i-SAS (기관 정보 수집) | 쿠콘 | `iSAS.exe` (추정) | 금융·공공 기관 자료를 가져올 때 쓰는 프로그램 | 끄기 권장(필요할 때만 실행) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 20 | AnySign4PC (인증서 서명) | 한국정보인증 | `AnySign4PC.exe` (추정) | 공동인증서로 전자서명을 하는 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 21 | SignGATE (인증서 서명) | 한국정보인증 | `SignGATE.exe` (추정) | 전자서명 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 22 | MagicLine (인증서 서명) | 드림시큐리티 | `MagicLine4NX.exe` (추정) | 전자서명·인증서 보안 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 23 | MagicXSign (전자서명) | 드림시큐리티 | `MagicXSign.exe` (추정) | 전자서명 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 24 | KSign Access (인증서 서명) | 코스콤 계열 | `KSignAccess.exe` (추정) | 전자서명 보조 프로그램 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 25 | yessign (금융결제원 인증서) | 금융결제원 | `yessign.exe` (추정) | 공동인증서를 관리하는 프로그램 | 끄기 권장(필요할 때만 실행) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 26 | 알약 (백신) | 이스트시큐리티 | `ALYac.exe, AYRTSrv.exe` (추정) | 실시간 감시를 하는 백신 | 켜 두기 권장 | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 27 | 오즈리포트 (출력 도구) | 포시에스 | `OZReport.exe` (추정) | 은행 사이트에서 문서를 인쇄할 때 쓰는 리포트 출력 프로그램 | 끄기 권장(필요할 때만 실행) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |
| 28 | SGXaccx (자산 관리) | (우리은행 안내 기준) | `SGXaccx.exe` (추정) | 통합 자산 관리·재무 설계를 돕는 보조 프로그램 | 끄기 권장(필요할 때만 실행) | [우리은행 보안프로그램 안내](https://spot.wooribank.com/pot/Dream?withyou=CQSCT0089) / 2026-12-11 |
| 29 | FWGrid (대용량 데이터 표) | (우리은행 안내 기준) | `FWGrid.exe` (추정) | 기업뱅킹에서 대용량 데이터를 표로 보여 주는 보조 프로그램 | 끄기 권장(필요할 때만 실행) | [우리은행 보안프로그램 안내](https://spot.wooribank.com/pot/Dream?withyou=CQSCT0089) / 2026-12-11 |
| 30 | Nexacro 런타임 | 투비소프트 | `nexacro.exe` (추정) | 일부 금융 사이트가 쓰는 화면 구성 런타임 | 끄면 해당 사이트 이용 때만 다시 실행(불편 작음) | [하나은행 보안프로그램 설치 안내](https://biz.kebhana.com/common/installSecurityModule.jsp) / 2026-12-11 |

## 3. 판단 기준

- `keep`: 백신처럼 상시 보호가 목적인 항목(안랩 V3, 알약). 끄면 보호가 사라진다.
- `optional`: 키보드 보안·인증서 서명·방화벽처럼 은행·증권 사이트 이용 때 필요한 항목. 시작 시 꺼도 해당 사이트에서 다시 설치·실행을 요구할 수 있어, 쓰지 않으면 끄고 쓰면 두는 선택으로 안내한다.
- `disable`: 인증서 복사, 출력물 위변조 방지, 통합 설치 관리처럼 특정 작업 때만 필요한 보조 프로그램.
- 어느 쪽이든 '삭제'를 권하지 않는다. 시작 시 실행만 끄는 것이며, 앱은 변경 이력으로 되돌릴 수 있다.
- 매칭은 실행 파일명(정확 일치)으로 한다. 게시자 조건은 서명 정보를 확인하지 못한 항목에는 걸지 않았다(안랩 V3만 예외로 게시자 조건 없이 파일명 두 개를 쓴다).

## 4. 한계

- **실행 파일명은 대부분 추정이다.** 검색 결과에서 파일명을 확인한 것은 `TouchEn_nxKey_32bit.exe`, `StSess.exe`, `ASDSvc.exe`, `ASDWsc.exe`, `npkcmsvc.exe` 5개뿐이고, 나머지 25개는 제품명으로 짐작했다. 빗나가면 설명이 붙지 않을 뿐 다른 항목에 잘못 붙을 위험은 낮지만, 틀린 파일명을 정의 파일에 오래 두지 않도록 M1 이후 사람 확인 체크리스트(실제 PC의 시작 프로그램 목록과 대조)에 넣는다.
- `source.verification=documented`는 '출처 페이지에서 제품과 용도를 확인했다'는 뜻이며, 실행 파일명이나 시작 프로그램 등록 여부까지 보증하지 않는다.
- 일부 항목(SGXaccx, FWGrid, KSign Access)은 게시자를 출처에서 확인하지 못했다. 게시자 열에 '출처 기준' 등으로 표시했다.
- 제품은 자주 개편되어 파일명·버전이 바뀐다. 정의 파일은 `version`을 올려 갱신한다.
- 안랩 V3와 같은 백신 항목은 '상위 30개'에 넣었지만 금융 전용 에이전트가 아니다. 시중 백신은 이외에도 많다.
- 웹 검색 결과를 바탕으로 했고 각 벤더 사이트를 전부 열람하지는 못했다(안랩 FAQ PDF는 읽을 수 없었다).
