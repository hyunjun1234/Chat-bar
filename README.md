<div align="center">
  <img src="images/icon.png" width="128" height="128" alt="Chat Bar 아이콘">
  <h1>Chat Bar</h1>
  <p>Google Chat에 안 읽은 메시지가 있으면 Mac 메뉴 막대에 빨간 점을 띄웁니다.</p>

  [![Download](https://img.shields.io/github/v/release/hyunjun1234/Chat-bar?label=download&style=flat-square)](https://github.com/hyunjun1234/Chat-bar/releases/latest/download/ChatBar.dmg)
  ![macOS 14+](https://img.shields.io/badge/macOS-14%2B-blue?style=flat-square)
</div>

![메뉴 막대에 표시된 Chat Bar](images/menubar.png)

Google Chat은 메뉴 막대 아이콘이 없어서 Dock이나 창을 봐야 새 메시지를 알 수 있습니다. Chat Bar를 켜 두면 메뉴 막대에서 바로 보이고, 아이콘을 누르면 Google Chat이 열립니다.

## 설치

**[ChatBar.dmg 내려받기](https://github.com/hyunjun1234/Chat-bar/releases/latest/download/ChatBar.dmg)**

macOS 14 이상이 필요합니다. Google Chat은 Chrome에서 앱으로 설치되어 있어야 합니다. 아직이라면 [아래](#google-chat을-앱으로-설치하기)를 먼저 하세요.

1. `ChatBar.dmg`를 열고 Chat Bar를 Applications 폴더로 끌어다 놓습니다.
2. Chat Bar를 실행합니다. Apple 공증을 받지 않은 앱이라 처음에는 열리지 않습니다. 경고 창에서 **완료**를 누릅니다.
3. **시스템 설정 > 개인정보 보호 및 보안**을 열고 맨 아래에서 **그래도 열기**를 누릅니다.
4. **시스템 설정 > 개인정보 보호 및 보안 > 손쉬운 사용**에서 Chat Bar를 켭니다.

2번과 3번은 터미널 명령 한 줄로 대신할 수 있습니다.

```sh
xattr -dr com.apple.quarantine "/Applications/Chat Bar.app" && open "/Applications/Chat Bar.app"
```

### Google Chat을 앱으로 설치하기

1. Chrome에서 [chat.google.com](https://chat.google.com)을 엽니다.
2. 오른쪽 위 점 세 개 메뉴에서 **저장 및 공유 > 페이지를 앱으로 설치**를 누릅니다.

## 사용법

| 아이콘 | 상태 |
|:---:|---|
| <img src="images/read.png" width="24" alt="초록 말풍선"> | 안 읽은 메시지 없음 |
| <img src="images/unread.png" width="24" alt="빨간 점이 붙은 초록 말풍선"> | 안 읽은 메시지 있음 |
| <img src="images/offline.png" width="24" alt="회색 말풍선"> | Google Chat이 꺼져 있음 |
| <img src="images/permission.png" width="24" alt="느낌표가 있는 회색 말풍선"> | 손쉬운 사용 권한이 꺼져 있음 |

- **왼쪽 클릭**: Google Chat을 엽니다. 꺼져 있으면 실행합니다.
- **오른쪽 클릭**: 메뉴를 엽니다. Mac을 켤 때마다 자동으로 띄우려면 여기서 **로그인 시 자동 실행**을 켜세요.
- **Google Chat에서 Cmd+W**: 마지막 창이면 앱을 끄지 않고 숨깁니다. 그래서 창을 닫아도 새 메시지를 계속 알 수 있습니다. 완전히 끄려면 Cmd+Q를 누르세요. 창 왼쪽 위의 빨간 닫기 버튼을 누르면 앱이 꺼집니다.

## 문제 해결

### 메시지가 왔는데 빨간 점이 안 떠요

Dock의 Google Chat 아이콘에 빨간 배지가 있는지 보세요. Chat Bar는 이 배지를 보고 빨간 점을 띄웁니다.

- Dock에도 배지가 없으면 **시스템 설정 > 알림**을 여세요. 목록에 Google Chat이 있으면 **알림 허용**과 **응용 프로그램 아이콘에 배지 표시**를 켭니다. [꺼져 있으면 배지가 뜨지 않습니다](https://developer.chrome.com/blog/notification-attribution-macos).
- Dock에만 배지가 있으면 설치 4번의 손쉬운 사용 권한을 껐다가 다시 켜세요.

### 새 버전을 설치했더니 느낌표가 떠요

손쉬운 사용 목록에서 Chat Bar를 `-` 버튼으로 지운 다음 다시 추가하세요. 버전이 바뀌면 이전에 준 권한이 적용되지 않습니다.

### 메뉴 막대에 아이콘이 안 보여요

macOS 26 이상에서는 **시스템 설정 > 메뉴 막대**에서 Chat Bar가 켜져 있어야 합니다.

### Google Chat을 켰는데도 회색이에요

chat.google.com이 아닌 다른 주소에서 설치한 앱일 수 있습니다. 아래 명령을 실행한 다음 Chat Bar를 껐다 켜세요.

```sh
defaults write com.local.chatbar targetBundleID "$(mdls -raw -name kMDItemCFBundleIdentifier ~/Applications/Chrome\ Apps.localized/Google\ Chat.app)"
```

## 개인정보

메시지 내용은 읽지 않고, 인터넷에도 연결하지 않습니다. 손쉬운 사용 권한은 2초에 한 번 Dock 배지를 확인하고, Cmd+W를 눌렀을 때 Google Chat 창을 다루는 데만 씁니다. 키 입력은 Google Chat이 맨 앞에 있을 때 Cmd+W 하나만 받습니다.

## 삭제

1. 아이콘을 오른쪽 클릭해 **로그인 시 자동 실행**을 끄고 **종료**를 누릅니다.
2. Applications 폴더에서 Chat Bar를 지웁니다.

## 직접 빌드하기

Xcode 없이 Command Line Tools만 있으면 됩니다.

```sh
git clone https://github.com/hyunjun1234/Chat-bar.git
cd Chat-bar
./build-app.sh --install   # /Applications에 설치하고 실행
./make-dmg.sh              # ChatBar.dmg 만들기
./test.sh                  # 테스트
```

## 확인한 환경

2026-12-29, Chat Bar 1.1, macOS 27.2.1, Chrome 159 기준입니다.

| 항목 | 결과 |
|---|---|
| Apple 실리콘 Mac | 확인 |
| Intel Mac | Rosetta에서만 확인, 실제 기기는 미확인 |
| Google Chat 켜짐, 꺼짐 표시 | 확인 |
| 안 읽은 메시지 빨간 점 | 확인 |
| Cmd+W로 숨긴 상태에서 빨간 점 | 미확인 |

Google과 관계없는 개인 프로젝트입니다.
