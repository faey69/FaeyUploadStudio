# Faey Upload Studio 1.0.0

Unity で複数の VRChat アバターを順番にビルドしてアップロードします。最初は 1 体だけを選び、更新先と公開範囲を確認してください。

## 導入・更新・削除

1. プロジェクトをバックアップします。動作確認環境は Unity 2022.3.22f1 と VRChat SDK - Avatars 3.10.7 です。Creator Companion でアバター用プロジェクトを用意し、先に SDK を導入してください。
2. Git やローカルから導入した場合は Package Manager で Faey Upload Studio を削除し、コンパイル完了を待ちます。以前の手動コピーも取り除きます。二重に導入するとアセンブリや GUID が競合します。UserSettings は残してください。
3. ZIP を展開し、Assets → Import Package → Custom Package で FaeyUploadStudio-1.0.0.unitypackage の全項目をインポートします。削除する場合は Assets/Faey/UploadStudio だけを削除します。オンラインのアバターは残ります。
4. Tools → Faey → Upload Studio を開きます。VRChat SDK の Builder でログインし、そのまま開いておきます。言語設定はほかの Faey Studio と共通です。自動では日本語環境で日本語、それ以外で英語になります。

## 初回のアップロード

1. 保存済みシーンのアバターのルート、または Project のプレハブを青い枠にドロップします。シーンのスキャンには非アクティブなアバターも含まれます。フォルダーの更新では直下の対象プレハブだけが追加されます。▲ ▼ で順番を変更します。× で行を削除すると、その行の復旧履歴も消えます。
2. 対象の行をチェックし、行を開きます。全体と行の両方で選択したプラットフォームにアップロードします。PC、Android（Quest）、iOS のうち必要なビルドモジュールを Unity Hub で追加してください。モバイルの実アップロードは未検証です。
3. 「情報を取得」で登録済みの内容を確認し、「事前チェック」で参照切れ、スクリプト、ID、画像、同名候補を確認します。この操作ではアップロードしません。
4. 「ビルドしてアップロード」を選び、各 ID、公開範囲、警告、画像、保存先を確認して続行します。処理中も SDK の確認に対応できるようにしてください。完了後にオンラインで確認し、シーンを保存します。

## 新規作成と上書き

Blueprint ID はオンラインのアバターを識別します。既存 ID ではそのモデルを上書きし、オンラインの名前を維持します。ID の切り離しは元のオブジェクトやプレハブを変更するため、先に ID を控えてください。

ID がない場合は新規作成です。名前は指定したアップロード名、空欄ならルート名です。開始前にルート名、取得できるプレハブのファイル名、指定名をアカウント内の名前と照合します。大文字小文字と前後の空白は区別しません。別名の重複は検出できません。同名候補の ID と画像を確認し、既存 ID の使用、別の新規作成、スキップを選びます。確認できない場合はログイン状態を確認してください。

Hierarchy のインスタンスから元のプレハブへ ID を適用することはありません。Project のプレハブは一時コピーで処理します。新規 ID の書き戻しは初期設定でオフです。有効にすると対象の全プラットフォームで成功後に保存します。共通の素体に書き込むと、複数の衣装に同じ ID が継承されることがあります。衣装ごとに別のバリアントを用意し、保存先を確認してください。手動 ID の保存は行ごとに設定します。

## アバター情報と画像

新規は非公開で「アバター情報の既定値」を使います。説明、スタイル 2 件、タグ最大 10 件、コンテンツ警告 5 項目を確認します。警告は自動判定されません。説明が空欄の場合、VRChat が名前を使用することがあります。既存 ID では初期設定でオンラインの情報、公開範囲、画像を維持します。既定値や個別設定を適用すると空欄も反映されます。公開への変更と警告の削除は慎重に確認してください。

新規のサムネイルは 800 × 600 のサイズで編集モードから自動撮影します。プレビューでホイール操作、ドラッグ、右ドラッグにより拡大縮小、移動、回転を調整できます。ビルド後の表示と異なる場合はプロジェクト内の PNG または JPEG を指定してください。画像や情報は全プラットフォームで共通です。

## 権利確認と利用条件

VRChat SDK 3.8.0 のリリースノートにある原文とリンクを下記に掲載しています。Faey は Unity のセッションごと、コンテンツ ID ごとに本人の確認が必要と解釈しています。既存 ID はビルド前に順番に確認し、新規は SDK が ID を発行する途中で確認する場合があります。本人が SDK の Builder 下部または Unity ダイアログで回答してください。見失ったら「VRChat SDK を表示」を押します。Builder の選択と異なる場合があるため、送信先は Upload Studio で確認します。

本ツールは非公式です。同意の代行は行いません。利用する権利がある素材だけを扱い、下記の利用規約（特に 8.4、13.2）、SDK ライセンス、素材の規約を確認してください。SDK の使用だけで外部ツールによる自動処理が許可されるとは限りません。

## よくある質問と復旧

メニューがない場合は Console の最初のエラー、SDK の導入状況、二重インストールを確認します。処理が進まない場合は SDK の確認画面、プラットフォームの切り替え、一時停止を確認してください。

失敗時は初期設定で再試行せず次へ進みます。既存 ID は最大 3 回まで再試行を設定できます。新規作成は自動再試行しません。中止しても送信済みの情報は戻りません。「アップロード結果と復旧」で保存された ID をオンラインで確認し、VRChat 側も確認します。404 や ID の発行だけでは成否を判断できません。作成済みなら同じ ID で残りだけ更新します。警告付きで完了した場合はスタイルや ID の保存を確認し、重複作成を避けます。

設定では待ち時間、失敗時の続行・一時停止・停止、元のプラットフォームへの復帰、メモリ解放、撮影背景、成功後の非アクティブ化、完了音を変更できます。Unity の再起動だけでは再開しません。任意の Webhook は件数と経過時間を送信します。URL は Unity 終了時に破棄されます。UserSettings/FaeyUploadStudio.asset とログは公開しないでください。

# Faey Upload Studio 1.0.0 · English

Build and upload a queue of VRChat avatars in Unity. Start with one private avatar so you can verify its destination and appearance before processing a larger queue.

## Install, upgrade or remove

1. Back up your project. Use Creator Companion to prepare an Avatars project with the SDK installed first. Tested with Unity 2022.3.22f1 and VRChat SDK - Avatars 3.10.7. The SDK is a separate dependency.
2. Switching from the Git or local package? Remove Faey Upload Studio in Package Manager and let Unity finish compiling. Remove any manually copied duplicates. Preserve UserSettings. Two copies can cause duplicate assemblies or GUID conflicts.
3. Extract the ZIP. In Assets → Import Package → Custom Package, select FaeyUploadStudio-1.0.0.unitypackage and import everything. To uninstall, remove only Assets/Faey/UploadStudio. This leaves online avatars and local user settings in place.
4. Open Tools → Faey → Upload Studio. Sign in through the VRChat SDK Builder and keep it open. The language menu is shared with other Faey Studios. Auto selects Japanese on Japanese systems and English elsewhere.

## Your first upload

1. Drop avatar roots from saved scenes or Project prefabs into the blue box. Scan Scenes includes inactive avatars. Refresh adds eligible prefabs directly inside the chosen folder. Use ▲ and ▼ to reorder. Removing a row with × discards its recovery history and framing.
2. Check the rows to process. Expand each to review its source, name, ID and allowed platforms. Only targets selected both globally and on the row run. Install the relevant Unity Hub modules for PC, Android (Quest) or iOS. Live mobile uploads remain unverified.
3. Fetch Details reads existing avatars, including unchecked rows. Precheck checks sources, scripts, IDs, images and possible name matches. Neither action uploads anything.
4. Choose Build & Upload. Review IDs, visibility, warnings, images and prefab paths. Continue when ready. Stay available for SDK prompts. Verify the result online and save your scene.

## Will this overwrite an avatar?

An existing Blueprint ID targets that online avatar. Uploading replaces its model and retains its online name. Detach ID changes the source, potentially a prefab asset. Record the ID first.

Without an ID, a new avatar uses Custom Upload Name or the root name. Before the batch, Upload Studio compares the root name, source prefab filename when available and custom name against your account. It ignores case and surrounding spaces. Different names can hide duplicates. Check the ID and image before choosing Use Existing ID, Create New Anyway or Skip Avatar. If the account check fails, check your SDK login.

Hierarchy instances keep their changes in the scene. Upload Studio never applies the ID from a scene instance to its base prefab. Project prefabs use temporary instances. Saving new IDs to prefab assets is off by default and happens only after all selected platforms succeed when enabled. Other outfits may inherit an ID written to a shared base. Use separate variants and check the asset path. Manual ID updates have a separate save checkbox.

## What changes online?

New avatars start private with Default Avatar Information. Review the description, two styles, up to ten author tags and five content warnings. You decide which warnings apply. VRChat may substitute the name for a blank description. Existing avatars keep online information, visibility and image by default. Choosing defaults or custom information replaces editable fields, including blanks. Review public access and warning removals carefully. Marketplace-linked avatars are skipped.

New avatars default to an 800 × 600 Edit Mode capture. In Preview Thumbnail, scroll to zoom, drag to move and right-drag to rotate. Build-time changes can look different. Use a project PNG or JPEG if needed. Images and information are shared across platforms and can change even if a later build fails.

## Why did the queue pause?

Faey interprets the SDK notice below as a personal decision per content ID and Editor session. Existing IDs are checked individually before building. New IDs can prompt during creation. Respond yourself in Builder or the Unity dialog. Show VRChat SDK returns to a hidden prompt. Check the destination in Upload Studio because Builder can display a different selection. Restarting Unity may prompt again.

This independent tool never accepts consent for you. Upload only material you have rights to use. Read the terms, especially sections 8.4 and 13.2, the SDK license and asset licenses. Using SDK methods alone does not establish VRChat approval of automated workflows.

## Troubleshooting and recovery

Missing menu? Resolve the first Console error and check for an absent SDK or duplicate installations. Waiting? Check Builder, platform switching and the pause controls.

The default is zero retries and Continue. Existing updates allow up to three additional attempts. New creations never retry automatically. Stop cannot undo completed changes. In Upload Results & Recovery, choose Verify Saved ID Online and check your VRChat account. A reserved ID or 404 alone cannot establish the outcome. For a completed creation, use the existing ID for remaining platforms. Only choose Retry as New after confirming no avatar exists. For Uploaded with warnings, check the style or prefab save result before doing anything else.

Settings include delay, error handling, platform restoration, memory cleanup, background, scene deactivation and completion sound. Reopening Unity never starts an upload. An optional webhook sends counts and elapsed time. Its URL lasts for the Editor session. Keep UserSettings/FaeyUploadStudio.asset and logs private.

## VRChat 公式資料 / Official references

“The modal only appears once per Unity Editor session and content ID.”
https://creators.vrchat.com/releases/release-3-8-0/#:~:text=The%20modal%20only%20appears

https://creators.vrchat.com/sdk/public-sdk-api/
https://hello.vrchat.com/legal
https://hello.vrchat.com/legal/sdk
https://hello.vrchat.com/community-guidelines

© 2027 Faey · MIT · LICENSE.txt · THIRD_PARTY_NOTICES.txt
