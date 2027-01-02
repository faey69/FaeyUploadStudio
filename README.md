# Faey Upload Studio 1.0.0

Build and upload VRChat avatars in sequence from the Unity Editor. Queue scene avatars alongside prefab assets and keep your order as you add more outfits.

[日本語ガイド・English guide](GUIDE.md) · [変更履歴・Changelog](CHANGELOG.md)

シーンやプレハブの VRChat アバターを順番にアップロードする Unity エディター拡張です。既存 ID への送信はモデルを上書きします。送信先を確認し、SDK の権利確認にはご自身で回答してください。

## Install

**Choose one installation method.** For the native download, remove any previous Git or disk installation in Package Manager, let Unity recompile and import every item in FaeyUploadStudio-1.0.0.unitypackage. The installer adds Assets/Faey/UploadStudio. Remove just that folder before switching back to UPM. Keep UserSettings private. See the [guide](GUIDE.md) for upgrade, removal and recovery.

**Git or local package**

Use a VRChat Avatars project with Unity 2022.3.22f1 and the VRChat Avatars SDK 3.10.7. In **Window → Package Manager → + → Add package from git URL**, paste

```text
https://github.com/faey69/FaeyUploadStudio.git?path=/com.faey.uploadstudio
```

Alternatively, clone this repository and use **Add package from disk** with [package.json](com.faey.uploadstudio/package.json). Open **Tools → Faey → Upload Studio** and sign in through the VRChat SDK Builder. Keep Builder open.

## Prepare a queue

1. Select a single folder under Assets and click **Refresh**. Only direct child .prefab files with an avatar descriptor on the root qualify. New entries append in asset-path order. Refresh preserves existing order, checkboxes, results and unavailable entries. A removed prefab can return on the next refresh.
2. You can also drop avatar roots from saved scenes or prefab assets into the blue box. **Scan Scenes** includes inactive objects. Save new scene objects first. **Sort by Hierarchy** places scene avatars first in Hierarchy order. Prefabs keep their relative order. The button is disabled for a prefab-only queue.
3. Check the avatars to upload. Each row header has **Locate** to select the object, **▲** and **▼** to reorder it, and **×** to remove it from the queue. These controls work while the row is collapsed. Expand a row to see whether it is a scene object, a Hierarchy prefab instance, a Project prefab asset or a Project prefab variant. Use **Detach ID** to remove its Blueprint ID. This changes the source, including a prefab asset if selected. Record the old ID first.
4. Expand a row without a Blueprint ID to set **Custom Upload Name**. Leave it blank to use the prefab or Hierarchy root’s name. The override is saved with this queue entry. It only names new avatars. Updating an existing ID keeps its online name.

**Fetch Details** refreshes the online name, avatar information and thumbnail for every queued avatar with a Blueprint ID, including unchecked rows. Sign in to VRChat first. Expand a row to see its details.

**Precheck** checks selected rows locally for missing sources, descriptors or scripts, duplicate Blueprint IDs across the queue, and missing, corrupt or unsupported files when Custom Thumbnail is selected. It also flags earlier creation attempts that need review in **Upload Results & Recovery**. Precheck also runs the online name check below. Neither button builds or uploads an avatar.

### Default Avatar Information / アバター情報の既定値

Expand **Default Avatar Information** above the queue to set the description, primary and secondary styles, up to ten author tags and five content warnings. Sign in to load styles from the SDK. Click **Add Tag** for each tag. Spaces become underscores and letters are lowercased. Review warnings individually. Upload Studio cannot detect avatar content. Shared defaults and custom drafts are saved locally in this project's UserSettings. **Reset Default Information** clears the shared fields, including for existing rows using defaults. It leaves custom drafts intact.

| Row setting | What happens when you upload |
| --- | --- |
| **Keep Online Information** | Default for existing IDs. Updates the model and keeps the online name, description, author tags, styles and warnings. |
| **Use Default Information** | Default for new avatars. Uses the current shared fields. Selecting this on an existing ID replaces its editable fields across platforms, including clearing values where defaults are blank. |
| **Custom Information** | Uses the row’s own fields. **Copy Defaults to Custom** and **Copy Online Information to Custom** replace this draft. Switching modes keeps the draft. Fetch details first to copy online values. |

Names, thumbnails and visibility are independent. New avatars default to **Private**. Existing IDs keep their visibility unless you change it on that row. Choosing a name match always keeps the online information, visibility and thumbnail. For a manual ID, use **Fetch Information for This ID** in recovery. Confirm the destination before replacing anything.

Before building, review each destination, the resulting fields, public count and any changes. Making an avatar public or removing warnings requires explicit confirmation. Only share assets you have permission to share. VRChat-locked warnings and system tags are preserved. The first eligible platform applies changes once. Successful updates return to keeping online information and visibility. The SDK can save changes before the bundle finishes, so recheck online after failure or cancellation.

SDK 3.10.7 can omit styles when reserving an ID or when only styles changed. Upload Studio checks affected uploads and uses the SDK’s `UpdateAvatarInfo` with the current online record if the reviewed styles are missing and the other reviewed fields still match. For a new avatar with a blank description, VRChat may return the avatar name as the description. Upload Studio accepts this exact match during style verification and later platform passes. It preserves the returned text. Existing IDs and custom descriptions still require an exact description match.

**Uploaded with warnings** means the SDK confirmed the upload but style verification or prefab ID saving failed. The completed platform and ID remain in **Upload Results & Recovery**. Check the ID online and use **Copy Warning Log** for details. The batch counts these rows separately, skips their remaining platforms and continues with the next avatar. Do not create another avatar to fix the warning.

新規アバターの説明が空欄の場合、VRChat が説明にアバター名を使用することがあります。名前と完全に一致する場合に限り、その説明を維持したままスタイルの確認や次のプラットフォームの処理を続けます。「アップロード済み（警告あり）」は、アップロード後にスタイルの確認またはプレハブへの ID 保存ができなかったことを示します。残りのプラットフォームをスキップし、次のアバターに進みます。新規作成せず、保存された ID をオンラインで確認してください。

一覧の上の「アバター情報の既定値」で説明、スタイル、作者タグ、コンテンツ警告を設定します。新規アバターの初期設定は既定値・非公開です。既存 ID ではモデルを更新し、情報と公開範囲は変更を指定しない限り維持します。「既定の情報を使用」「個別に設定」を選ぶと全プラットフォームで編集可能な項目が置き換わり、空欄の値は削除されます。名前とサムネイルは共有しません。警告は自動判定されません。公開への変更や警告の削除はビルド前に確認が必要です。アップロードに失敗しても変更が残る場合があるため、再試行前にオンラインの状態を確認してください。

### Possible Duplicate Avatars / 重複の可能性があるアバター

Sign in to the VRChat SDK. For new uploads, **Precheck** and **Build & Upload** compare the root name, the source prefab filename when available, and the custom upload name against your online avatars. Matching ignores case and surrounding whitespace. A different name can still be the same avatar. Verify the destination before continuing.

The batch reads the account list again and resolves all name matches **before** upload review, SDK agreements, builds or platform switches. If it cannot complete this check, it stops before building. Batches with only known IDs do not need the list. **Retry as New** also checks names.

- **Use Existing ID** selects one online destination. Compare the name, ID and thumbnail when available. The update keeps its online name, information, visibility and image. Uploading applies the ID to a scene instance. A prefab upload uses a temporary instance and leaves the asset unchanged. An ID already assigned to another queued source or selected for another update cannot be chosen twice.
- **Create New Anyway** explicitly creates a separate avatar after review.
- **Skip Avatar** unchecks that entry.

Precheck never sets a Blueprint ID on the source. **Clear Decision** in the expanded row lets you reconsider. Decisions are temporary. The tool checks the account, source and current matches again before reusing a decision. Online names and thumbnails are for comparison only. The SDK can still prompt during creation of a new ID.

Blueprint ID がない項目の「アップロード名」は任意です。空欄の場合はプレハブまたは Hierarchy のルート名を使用します。既存 ID の更新ではオンラインの名前を維持します。事前チェックと一括処理の開始時に、ルート名、取得できる場合は元のプレハブ名、指定したアップロード名を自分のオンラインアバターと照合します。大文字と小文字、前後の空白は区別しません。

一致した場合はビルドやプラットフォーム切り替えの前に、名前、ID、表示可能なサムネイルを確認し、「既存 ID を使用」「別のアバターとして新規作成」「このアバターをスキップ」から選択してください。事前チェックでは元の ID を変更しません。既存 ID を選ぶとアップロード時にシーンのインスタンスに適用されます。プレハブアセットは変更されません。新規作成を含む場合、照合できなければビルドを開始しません。

Click **×** beside a notice to dismiss it. Dismissing a warning or error leaves upload checks and failure logs intact.

## Thumbnails

Expand an avatar’s row and choose **Thumbnail**. For a manual upload, use the selector below the destination ID in the results list.

- **Keep Online Thumbnail** is the default for existing IDs, including queues saved before this option was added. No image is sent. **Fetch Details** shows the current image when available.
- **Automatic Capture** is the default for new avatars. Click **Preview Thumbnail** to adjust it.
- **Custom Thumbnail** uses a PNG or JPEG from the project. Select a texture to preview it. **Clear** removes the selection and leaves this mode active, so precheck will block the upload until you choose an image or change modes.

Switching modes keeps the framing and image selection. A replacement applies only to the chosen ID and upload route. Changing the destination requires a new selection. Review each action and the replacement count before continuing. The first confirmed upload returns the selector to **Keep Online Thumbnail**. Later platforms use the same online image.

The SDK updates the shared image before the platform bundle. After cancellation or failure, check VRChat before retrying. If the image already changed, choose **Keep Online Thumbnail**. Automatic retries stop if the image URL changes between attempts.

既存のアバターでは、以前に保存したキューも含めて **現在のサムネイルを維持** が初期設定です。変更する場合は **自動撮影** または **カスタムサムネイル** を選びます。新規アバターでは自動撮影が初期設定です。カスタム画像にはプロジェクト内の PNG または JPEG を指定します。**クリア** した場合は、画像を選び直すか撮影方法を変更してください。構図と画像の選択はモードを切り替えても保持されます。

手動で ID を指定する場合は、結果一覧の ID 欄の下で選択してください。変更先の ID と件数を確認してから続行してください。サムネイルは全プラットフォームで共通です。最初のアップロードが成功すると維持に戻ります。失敗やキャンセルの場合でも画像だけが変更されていることがあります。再試行前に VRChat で確認し、反映済みなら維持を選んでください。

### Framing

With **Automatic Capture**, click **Preview Thumbnail**. The default is an 800 × 600 full-body front view.

- Scroll over the image to zoom, drag to move the avatar in the frame, or right-drag to rotate the view.
- Use the sliders for finer adjustments. **Reset Framing** restores the default view for this avatar.
- Framing saves automatically with each queue entry. **Close Preview** or collapse the row when done. Removing the entry discards its framing.

**自動撮影** を選び、**サムネイルをプレビュー** をクリックします。初期設定では正面から全身を 800 × 600 で撮影します。画像の上でホイールを回すとズーム、ドラッグすると位置の調整、右ドラッグすると回転ができます。スライダーで微調整できます。構図はキューの項目ごとに自動保存され、行を閉じても保持されます。**構図をリセット** で初期設定に戻ります。キューから項目を削除すると、その構図も削除されます。

By default, captures use the active scene's skybox when enabled in the Scene view, or the Scene view background color otherwise. The PNG is opaque. To choose a solid color, turn off **Settings → Use Scene view background for thumbnails**. Existing custom colors are preserved.

The camera frames visible meshes and accessories on an isolated copy, even for an inactive root or Project prefab. Hidden children, particles and changes made by build-time plugins are excluded. Use a custom image if the preview differs from the finished avatar. The image is rendered again at upload time. The temporary PNG is removed after the attempt.

## Target platforms

Select **PC**, **Android (Quest)** and/or **iOS**. Expand a row to choose its **Allowed Platforms**. Only platforms checked both in **Target Platforms** and on that avatar are uploaded. Both start with the active Unity target. The choices are saved per project and apply to manual uploads too. For example, with PC and Android selected for the batch, a PC-only avatar uploads once and an avatar allowing both uploads twice using the same ID. Install missing build support through Unity Hub. Check compatibility and any SDK platform overrides for each avatar before starting.

Save your work first. Upload Studio processes the queue once per selected platform, starting with PC when selected. Unity may reimport assets and reload scripts between platforms. Keep the same account and SDK Builder open. **Settings → Return to original platform after upload** is on by default. Turn it off to stay on the last target and avoid one more reimport. Only planned target changes resume in the same Editor session. Reopening Unity never starts an upload.

Each new avatar uses one SDK-assigned ID across platforms. Expand a row to see completed platforms. A failed or skipped row stops for the rest of that batch. Earlier uploads remain online. Before retrying, select only the remaining platforms and check the destination ID. Use **Upload Results & Recovery** to verify the saved ID for a prefab whose asset has no ID. Prefab write-back and scene deactivation wait for the final selected platform.

## Upload

**Build & Upload** prepares the selected rows for the selected platforms. Review the eligible avatars, destination IDs and targets. Marketplace-linked avatars are skipped so sellers can use the SDK Builder’s warning and moderator notes. **Continue** starts the SDK checks. **Cancel** leaves without uploading.

Both new avatars and updates use the VRChat SDK’s public `BuildAndUpload` method. Keep the SDK Builder visible and respond to any ownership or other prompts there or in Unity. Continuing the review does not grant consent. The SDK assigns new IDs and may clear them after a failed build or declined agreement.

When the SDK displays its copyright agreement inside Builder, Upload Studio brings the SDK tab forward once for that prompt. Answer at the bottom of Builder. If you switch away, **Show VRChat SDK** returns to the panel during checks and uploads. The SDK may also show a separate Unity dialog. Check the upload destination in Upload Studio, since Builder’s selected avatar may be different. Switching tabs never accepts an agreement.

SDK の Builder 内に権利確認が表示されると、その確認ごとに一度だけ SDK タブが前面に出ます。Builder 下部でご自身で回答してください。別のタブに移動した場合は「VRChat SDK を表示」で戻れます。Unity のダイアログで確認を求められる場合もあります。Builder の選択と異なることがあるため、アップロード先は Upload Studio で確認してください。タブの切り替えで同意することはありません。

For existing IDs, including manual destinations, Upload Studio invokes the [public SDK](https://creators.vrchat.com/sdk/public-sdk-api/) agreement check in queue order before the first build or platform switch. Check the current name and ID in Upload Studio. Answer each prompt yourself. A declined or unverified upfront agreement stops the batch before any builds. VRChat manages consent per ID and Unity session and may prompt again. New avatars receive an ID inside the SDK creation flow, so their prompts can still appear during the batch.

既存 ID（手動指定を含む）の権利確認は、最初のビルドやプラットフォーム切り替えの前にキューの順番で行います。Upload Studio に表示される名前と ID を確認し、VRChat SDK の各ダイアログにご自身で回答してください。事前確認を拒否した場合や確認できなかった場合は、ビルドを開始しません。Unity の再起動後などに再確認を求められる場合があります。新規アバターは作成時に ID が発行されるため、一括処理の途中で確認が表示されることがあります。

Successful items become unchecked. **Skip** requests cancellation of the current item. **Stop** also prevents the next one from starting. Some SDK operations must finish before cancellation takes effect. **Start Now** ends the delay. Existing avatar updates can retry up to three times. Ownership refusals and unconfirmed SDK success notifications do not trigger automatic retries. First uploads never retry automatically because a record may already exist. Check VRChat before retrying any interrupted operation. A reserved ID alone does not confirm success.

### Copyright & SDK Consent / 著作権と SDK の同意確認

Open **Copyright & SDK Consent** in the main window or batch review. **Open the agreement in the installed SDK** goes directly to the source of the text shown in Unity. The original English wording comes from `VRCCopyrightAgreement.AgreementText` in `Packages/com.vrchat.base/Editor/VRCSDK/Dependencies/VRChat/VRCCopyrightAgreement.cs`. In SDK 3.10.7 it reads

> By clicking OK, I certify that I have the necessary rights to upload this content and that it will not infringe on any third-party legal or intellectual property rights.

[VRChat’s SDK 3.8.0 release notes](https://creators.vrchat.com/releases/release-3-8-0/#:~:text=The%20modal%20only%20appears) describe the prompt frequency.

> The modal only appears once per Unity Editor session and content ID.

**Faey’s interpretation** is that you need to decide for each avatar ID in each Unity session. This is why we ask the SDK to check existing IDs individually upfront and leave new IDs to the SDK during creation. Upload Studio never accepts the agreement for you. We use the [public SDK](https://creators.vrchat.com/sdk/public-sdk-api/). This independent tool has no VRChat endorsement. SDK availability alone does not establish permission for every automated workflow. Review the [Terms of Service](https://hello.vrchat.com/legal), particularly sections 8.4 on content rights and 13.2 on prohibited conduct including automated access, and the [SDK License](https://hello.vrchat.com/legal/sdk) when deciding whether to use it.

**Faey の解釈**では、Unity のセッションごと、アバター ID ごとにご自身で権利を確認する必要があります。そのため、既存 ID はビルド前に SDK で一件ずつ確認し、新規 ID は作成時に SDK で確認します。本ツールが同意を代行することはありません。メイン画面または一括処理の確認画面で「著作権と SDK の同意確認」を開くと、インストール済み SDK の原文を直接確認できます。利用の判断にあたっては、上記の利用規約（特に 8.4 と 13.2）および SDK ライセンスをご確認ください。

### Upload Results & Recovery / アップロード結果と復旧

1. Expand **Upload Results & Recovery** to see each result, source type, completed platforms and any failure log. **Copy Failure Log** preserves the last upload failure across local prechecks. Review it for private information before sharing.
2. For an avatar that started without an ID, click **Verify Saved ID Online**. This reads the saved ID with the signed-in account. It never changes the source or starts an upload. If the avatar exists and is eligible, **Use Existing ID** fills the destination field. Review it before pressing **Upload**. You can also paste a different ID you own.
3. If the SDK retained no ID, check your avatar list in VRChat yourself. A 404 can also mean the avatar is unavailable to your account. Only choose **Retry as New** after confirming there is no existing avatar. Clear any manual ID first. You’ll review just that entry. Cancelling leaves the creation safeguard in place.
4. A pending record, wrong owner, Marketplace lock or inconclusive lookup blocks a new attempt for a saved ID. Recheck later. The tool checks a missing saved ID again before requesting creation. If a platform already succeeded, update the existing avatar on the remaining platforms.

「アップロード結果と復旧」で元の種類、完了したプラットフォーム、エラーを確認できます。「保存された ID をオンラインで確認」は照会のみです。「既存 ID を使用」で入力欄に反映し、更新先を確認してください。ID が残っていない場合や 404 が返った場合でも、VRChat のアバター一覧を必ずご自身で確認してください。未作成と確認できた場合に限り、手動入力した ID を消して「新規作成を再試行」を選択してください。一部のプラットフォームで成功している場合は、既存 ID で残りを更新してください。

### Update a different existing avatar

Expand **Upload Results & Recovery** after the batch. The list retains new upload attempts, including failed ones. Check the returned ID online. Paste an existing Blueprint ID owned by the signed-in account, click **Upload** for that row and review the destination. Typing an ID never starts an upload. Updating an existing ID replaces that avatar's content. It does not delete the newly created avatar.

Scene uploads use the scene instance. Save your scene to keep ID or visibility changes. Prefab uploads use temporary instances. The manual ID stays local unless you enable **Also save the ID to the prefab after success**. Removing a row also removes its local history.

## Responsible use / ご利用にあたって

Faey Upload Studio is an independent tool unaffiliated with VRChat. Upload only material you own or have permission to upload, including outfits and accessories. Respect asset licenses, the [VRChat Terms of Service](https://hello.vrchat.com/legal) and [Community Guidelines](https://hello.vrchat.com/community-guidelines). Check each destination and back up your project. An update can overwrite existing online content.

Faey Upload Studio は VRChat 非公式のツールです。衣装やアクセサリーを含め、アップロードする権利があるものだけを使用してください。各素材の利用条件、[VRChat 利用規約](https://hello.vrchat.com/legal)、[コミュニティガイドライン](https://hello.vrchat.com/community-guidelines)を守ってください。更新すると既存のアバターが上書きされるため、事前にプロジェクトをバックアップし、アップロード先を確認してください。

## Settings and privacy

**Reset** at the bottom right of Settings selects the active platform, enables returning to it and restores a five-second delay, zero retries, automatic prefab ID saving off, the Scene view background, scene deactivation off and completion sound on. It asks before clearing a configured webhook. Your queue, per-avatar platform choices, selected folder, custom thumbnails and language stay unchanged.

**Save Blueprint IDs to prefab assets after upload** is off by default. Enable it to save a newly created avatar’s ID to the reviewed Project prefab after all selected platforms succeed. Check the asset path in the review. Changing a shared base can affect instances and variants that inherit the ID. Uploading a Hierarchy instance never applies the ID to its base prefab. Manual destinations keep their separate per-row checkbox.

**アップロード後にプレハブアセットに Blueprint ID を保存** は初期設定ではオフです。有効にすると、選択した全プラットフォームで成功した後、確認画面に表示されたプレハブに新規 ID を保存します。元のプレハブを変更すると、インスタンスやバリアントに ID が継承される場合があります。Hierarchy からのアップロードでは元のプレハブを変更しません。手動指定の ID は項目ごとのチェックボックスで設定します。

**Deactivate scene avatars after successful upload** turns off the scene avatar's root GameObject, like clearing the active checkbox in the Inspector. The Hierarchy eye icon and prefab assets stay unchanged.

**On Upload Error** controls what happens after a build or upload fails and any eligible retries finish. **Continue** (default) moves on. **Pause** waits for **Resume** or **Stop** when work remains. You can copy the failure log while paused. Resuming moves to the next upload and leaves the failed avatar out of later platform passes. **Stop** ends the rest of the batch. Precheck results, Marketplace exclusions and intentional skips do not trigger a pause.

**Free memory between uploads** is on by default. Unity unloads unused assets and runs garbage collection between avatar tasks. Turn it off to avoid cleanup delays. **Reset** restores both defaults.

**Retry Failed Uploads** sets the number of additional attempts for existing avatars. The default is zero, so a failed upload moves on under **Continue**. Existing projects retain their saved values. Settings also include delay, completion sound and an optional HTTPS webhook for Discord, Slack or Feishu. The endpoint is kept in Unity’s session state until the Editor closes. Only counts and elapsed time are sent. The queue, manual IDs, the account ID associated with each new creation attempt, remote names and diagnostic logs stay in UserSettings/FaeyUploadStudio.asset. Keep this file private. Check logs before sharing them.

Upload Studio supports English and Japanese only. The language menu uses the shared Faey Studio preference. **Auto / 自動** selects Japanese on Japanese systems and English elsewhere. SDK agreement text and raw diagnostics use the SDK's original wording.

## Development

[QueueChecks.cs](Tests/QueueChecks.cs) is for disposable projects only. Copy the package into Packages in a clean test project with FaeyUploadCheck in its directory name. Copy the test script into the embedded package's Editor directory. Run Unity with -batchmode -quit and -executeMethod Faey.Uploads.QueueChecks.Run, then reopen the same project with -executeMethod Faey.Uploads.QueueChecks.Reload. Tests use synthetic objects and simulated uploads. They do not verify real network uploads or webhook delivery.

With Android support installed, run QueueChecks.Android using -buildTarget Android between Run and Reload. Switch back with -buildTarget Win64 for Reload.

Run the separate graphics check with -batchmode -quit -executeMethod Faey.Uploads.QueueChecks.Capture on a machine with a graphics device. Omit -nographics for this check.

### Deferred idea: Play Mode thumbnail capture

Upload Studio currently captures in Edit Mode. Keep this as the default for fast, predictable batches. Revisit optional Play Mode capture if an avatar needs a runtime pose, expression or outfit state that the Edit Mode preview cannot show. Play Mode can run unrelated scene scripts and may still look different from VRChat.

If implemented, preserve the project's Reload Domain and Reload Scene settings. Test capture with domain reload both enabled and disabled. A cancelled or interrupted capture must leave the queue intact and must never start an upload on its own.

### 今後の検討案：再生モードでのサムネイル撮影

現在は編集モードで撮影します。一括処理の速さと安定性を優先し、今後も編集モードを標準とします。実行時のポーズや表情、衣装の状態を編集モードで再現できない場合に、再生モードでの撮影を選択肢として検討します。再生モードではシーン内のほかのスクリプトも動作し、VRChat 内と見た目が異なる場合があります。

実装する場合は、プロジェクトの Reload Domain と Reload Scene の設定を変更せず、Reload Domain のオンとオフの両方で動作を確認します。撮影をキャンセルした場合や中断した場合は、キューを保持し、勝手にアップロードを開始しないようにします。

## Acknowledgements

Faey Upload Studio is independently developed by Faey. Two open-source projects informed its design.

- [VRChat Batch Uploader](https://github.com/steinlogic/vrc-batch-uploader) by steinlogic (v1.6.0) inspired the batch upload and queue management workflow.
- [Continuous Avatar Uploader](https://github.com/anatawa12/ContinuousAvatarUploader) by anatawa12 inspired platform selection, batch settings and error handling.

Both projects use the MIT License. Their copyright and license notices are included in [ThirdPartyNotices.txt](com.faey.uploadstudio/ThirdPartyNotices.txt) inside the Unity package.

## License

[MIT](LICENSE) © 2027 Faey. The VRChat SDK is a separate dependency.
