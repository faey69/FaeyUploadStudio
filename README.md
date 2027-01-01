# Faey Upload Studio

Build and upload VRChat avatars in sequence from the Unity Editor. Queue scene avatars alongside prefab assets and keep your order as you add more outfits.

## Install

Use a VRChat Avatars project with Unity 2022.3.22f1 and the VRChat Avatars SDK 3.10.7. In **Window → Package Manager → + → Add package from git URL**, paste

```text
https://github.com/faey69/FaeyUploadStudio.git?path=/com.faey.uploadstudio
```

Alternatively, clone this repository and use **Add package from disk** with [package.json](com.faey.uploadstudio/package.json). Open **Tools → Faey → Upload Studio** and sign in through the VRChat SDK Builder. Keep Builder open.

## Prepare a queue

1. Select a single folder under Assets and click **Refresh**. Only direct child .prefab files with an avatar descriptor on the root qualify. New entries append in asset-path order. Refresh preserves existing order, checkboxes, results and unavailable entries. A removed prefab can return on the next refresh.
2. You can also drop avatar roots from saved scenes or prefab assets into the blue box. **Scan Scenes** includes inactive objects. Save new scene objects first. **Hierarchy Order** sorts loaded scene objects first, keeping the other rows in relative order.
3. Use the arrows and checkboxes to choose what runs. **Fetch Details** reads names and thumbnails from VRChat. **Precheck** checks for missing sources, scripts and duplicate IDs. **Locate** selects the object. **Detach ID** changes the source, including a prefab asset if selected. Record the old ID first.
4. For each avatar without a Blueprint ID, choose a PNG or JPEG thumbnail, preferably 800 × 600. The object name becomes the new private avatar name. Review the warning in the window and again when starting the batch.

## Upload

**Build & Upload** prepares the selected rows for the current build target. Check the eligible avatars, destination IDs, product reminders and the installed SDK's rights agreement. **Agree to All & Upload** authorizes only this reviewed batch. Cancel to leave without uploading. The SDK records agreement per ID. New avatars get an ID when their turn begins. The tool uses the SDK's internal Agree method for this step and stops the affected item if the method is unavailable. SDK changes may require a package update. Resolve any additional SDK prompts yourself.

Successful items become unchecked. **Skip** requests cancellation of the current item. **Stop** also prevents the next one from starting. Some SDK operations must finish before cancellation takes effect. **Start Now** ends the delay. Existing avatar updates can retry up to three times. First uploads never retry automatically because a record may already exist. Check VRChat before retrying any interrupted operation. A reserved ID alone does not confirm success.

### Update a different existing avatar

Expand **Avatars started without IDs** after the batch. The list retains new upload attempts, including failed ones. Check the returned ID online. Paste an existing Blueprint ID owned by the signed-in account, click **Upload** for that row and review the destination. Typing an ID never starts an upload. Updating an existing ID replaces that avatar's content. It does not delete the newly created private avatar.

Scene uploads use the scene instance. Save your scene to keep ID or visibility changes. Prefab uploads use temporary instances. The manual ID stays local unless you enable **Also save the ID to the prefab after success**. Removing a row also removes its local history.

## Settings and privacy

Settings include delay, update retries, hiding successful scene objects, completion sound and an optional HTTPS webhook for Discord, Slack or Feishu. The endpoint is held in memory. Only counts and elapsed time are sent. The queue, manual IDs, remote names and diagnostic logs stay in UserSettings/FaeyUploadStudio.asset. Keep this file private. Check logs before sharing them.

Auto, English and Japanese follow the shared Faey Studio setting. Simplified Chinese and Korean are local to Upload Studio. SDK agreement text and raw diagnostics use the SDK's original wording.

## Development

[QueueChecks.cs](Tests/QueueChecks.cs) is for disposable projects only. Copy the package into Packages in a clean test project with FaeyUploadCheck in its directory name. Copy the test script into the embedded package's Editor directory. Run Unity with -batchmode -quit and -executeMethod Faey.Uploads.QueueChecks.Run, then reopen the same project with -executeMethod Faey.Uploads.QueueChecks.Reload. Tests use synthetic objects and simulated uploads. They do not verify real network uploads or webhook delivery.

## License

[MIT](LICENSE) © 2027 Faey. Based on the workflow of [VRChat Batch Uploader](https://github.com/steinlogic/vrc-batch-uploader) by steinlogic, reviewed at v1.6.0. See the [upstream MIT notice](com.faey.uploadstudio/ThirdPartyNotices.txt). VRChat SDK is a separate dependency.
