#![windows_subsystem = "windows"]
use serde::{Deserialize, Serialize};
use std::{
    env, fs,
    io::{self, BufRead, BufReader, Write},
    path::Path,
    process::{ChildStdin, Command, Stdio},
    sync::Mutex,
};
use tauri::Manager;

#[derive(Serialize, Deserialize, Debug, PartialEq)]
#[serde(rename_all = "lowercase")]
enum Action {
    Snapshot,
    Refresh,
    Favorite,
    Play,
    Queue,
    Settings,
    Profile,
    Quests,
    Logs,
    Clearlogs,
    Clearcache,
}

#[derive(Serialize, Deserialize)]
#[serde(rename_all = "PascalCase", deny_unknown_fields)]
struct Request {
    action: Action,
    id: Option<String>,
    seconds: Option<u32>,
    queue: Option<Vec<String>>,
    options: Option<std::collections::BTreeMap<String, String>>,
    claim: Option<String>,
}
fn valid_id(id: &str) -> bool {
    id.len() == 11
        && id
            .bytes()
            .all(|c| c.is_ascii_alphanumeric() || matches!(c, b'-' | b'_'))
}
impl Request {
    fn valid(&self) -> bool {
        if self
            .claim
            .as_ref()
            .is_some_and(|c| self.action != Action::Quests || c.is_empty() || c.len() > 128)
            || self.options.as_ref().is_some_and(|o| {
                self.action != Action::Settings
                    || o.len() > 48
                    || o.iter().any(|(k, v)| k.len() > 48 || v.len() > 32)
            })
        {
            return false;
        }
        match self.action {
            Action::Favorite | Action::Play => {
                self.id.as_deref().is_some_and(valid_id)
                    && self.seconds.unwrap_or_default() <= i32::MAX as u32
                    && self.queue.is_none()
            }
            Action::Queue => self
                .queue
                .as_ref()
                .is_some_and(|q| !q.is_empty() && q.len() <= 5000 && q.iter().all(|x| valid_id(x))),
            _ => self.id.is_none() && self.seconds.is_none() && self.queue.is_none(),
        }
    }
    fn interactive(&self) -> bool {
        matches!(self.action, Action::Play | Action::Queue)
    }
}

// Bootstrap once in a staging directory. Never sync back into the installed profile.
fn import(root: &Path, roaming: &Path, local: &Path) -> io::Result<()> {
    if root.is_dir() {
        return Ok(());
    }
    let stage = root.with_extension("importing");
    fs::create_dir_all(&stage)?;
    for (sub, src, names) in [
        (
            "data",
            roaming,
            &["watch-history.json", "timecodes.json", "settings.json"][..],
        ),
        ("local", local, &["catalog.json"][..]),
    ] {
        let dest = stage.join(sub);
        fs::create_dir_all(&dest)?;
        for name in names {
            for suffix in ["", ".bak"] {
                let item = format!("{name}{suffix}");
                let source = src.join(&item);
                if source.try_exists()? {
                    fs::copy(source, dest.join(&item))?;
                }
            }
        }
    }
    fs::rename(stage, root)
}

static LOCK: Mutex<()> = Mutex::new(());
static PIPE: Mutex<Option<ChildStdin>> = Mutex::new(None);
#[derive(Deserialize)]
#[serde(tag = "kind", rename_all = "lowercase", deny_unknown_fields)]
enum Control {
    Area {
        bounds: [u16; 4],
        pane: Option<[u16; 4]>,
        crop: Option<u16>,
        edge: Option<[u16; 4]>,
    },
    Switch {
        id: String,
        seconds: Option<i32>,
    },
    Tool {
        name: String,
        value: Option<f64>,
        text: Option<String>,
    },
    Mini,
    Expand,
    Stop,
}
impl Control {
    fn message(self) -> Result<String, String> {
        match self {
            Self::Area { bounds, pane, crop, edge } => Ok(format!(
                "area:{}",
                serde_json::json!([bounds, pane, crop.unwrap_or_default().min(bounds[2].saturating_sub(1)), edge])
            )),
            Self::Switch { id, seconds } if valid_id(&id) && seconds.unwrap_or_default() >= 0 => {
                Ok(format!(
                    "switch:{id}:{}",
                    seconds.map(|x| x.to_string()).unwrap_or_default()
                ))
            }
            Self::Tool { name, value, text }
                if text.as_ref().is_none_or(|t| t.len() <= 512)
                    && !name.is_empty()
                    && name.len() <= 48
                    && name.bytes().all(|b| b.is_ascii_alphanumeric() || b == b'_')
                    && value.is_none_or(f64::is_finite) =>
            {
                Ok(format!("tool:{}", serde_json::json!([name, value, text])))
            }
            Self::Stop => Ok("stop".into()),
            Self::Mini => Ok("mini".into()),
            Self::Expand => Ok("expand".into()),
            _ => Err("Некорректный запрос плеера".into()),
        }
    }
}
#[tauri::command]
fn surface(control: Control) -> Result<bool, String> {
    let message = control.message()?;
    let mut pipe = PIPE.lock().map_err(|e| e.to_string())?;
    if let Some(input) = pipe.as_mut() {
        writeln!(input, "{message}").map_err(|e| e.to_string())?;
        return Ok(true);
    }
    Ok(false)
}

fn engine(
    window: tauri::WebviewWindow,
    root: &Path,
    request: Request,
) -> Result<serde_json::Value, String> {
    let _lock = LOCK
        .try_lock()
        .map_err(|_| "Дождитесь окончания операции.")?;
    let path = env::current_exe()
        .map_err(|e| e.to_string())?
        .with_file_name("engine")
        .join("JokerDBDTracker.exe");
    let mut command = Command::new(path);
    command.env_remove("TRACKER_SMOKE");
    command.env("TRACKER_LAUNCHER", env::current_exe().map_err(|e| e.to_string())?);
    #[cfg(feature = "smoke")]
    command.env("TRACKER_SMOKE", "1");
    if request.interactive() {
        let handle = window.hwnd().map_err(|e| e.to_string())?;
        command.env("TRACKER_PARENT", (handle.0 as isize).to_string());
    }
    let mut child = command
        .env("JOKERDBD_DATA_ROOT", root)
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::inherit())
        .spawn()
        .map_err(|e| format!("Не удалось открыть модуль просмотра. {e}"))?;
    let mut input = child.stdin.take().ok_or("stdin")?;
    writeln!(
        input,
        "{}",
        serde_json::to_string(&request).map_err(|e| e.to_string())?
    )
    .map_err(|e| e.to_string())?;
    if request.interactive() {
        *PIPE.lock().map_err(|e| e.to_string())? = Some(input);
    } else {
        drop(input);
    }
    let mut payload = None;
    let mut failed = false;
    let mut fullscreen = false;
    for line in BufReader::new(child.stdout.take().ok_or("stdout")?).lines() {
        let Ok(line) = line else { break };
        if line.starts_with('{') {
            payload = Some(line);
            continue;
        }
        #[cfg(feature = "smoke")]
        if let Ok(mut log) = fs::OpenOptions::new()
            .create(true)
            .append(true)
            .open("artifacts/stream15.log")
        {
            let _ = writeln!(log, "{line}");
        }
        if let Some(raw) = line.strip_prefix("tools:") {
            if let Ok(data) = serde_json::from_str::<serde_json::Value>(raw) {
                let _ = window.eval(format!(
                    "window.dispatchEvent(new CustomEvent('tracker-tools',{{detail:{data}}}))"
                ));
            }
            continue;
        }
        if line.starts_with("time:") {
            #[cfg(feature = "smoke")]
            {
                let _ = window.eval(format!("window.sample={}", serde_json::json!(line)));
            }
            continue;
        }
        if line == "failed" {
            failed = true;
            continue;
        }
        match line.as_str() {
            "fullscreen" => {
                fullscreen = true;
                let _ = window.set_fullscreen(true);
            }
            "restore" if fullscreen => {
                fullscreen = false;
                let _ = window.set_fullscreen(false);
            }
            "restore" | "effects" | "chat" | "comments" | "theater" => (),
            _ if line.strip_prefix("playing:").is_some_and(valid_id) => (),
            _ if line.strip_prefix("capture:").is_some_and(|s| s.parse::<u32>().is_ok()) => (),
            _ => continue,
        }
        let _ = window.eval(format!(
            "window.dispatchEvent(new CustomEvent('tracker-surface',{{detail:{}}}))",
            serde_json::json!(line)
        ));
    }
    *PIPE.lock().map_err(|e| e.to_string())? = None;
    if fullscreen {
        let _ = window.set_fullscreen(false);
    }
    let status = child.wait().map_err(|e| e.to_string())?;
    if failed {
        return Err("Не удалось запустить WebView2. Попробуйте открыть стрим ещё раз.".into());
    }
    if !status.success() {
        return Err(match status.code() {
            Some(3) => "Плеер занят в другом окне.",
            _ if request.action == Action::Refresh => {
                "Не удалось обновить каталог. Проверьте подключение к YouTube."
            }
            _ => "Модуль просмотра не смог выполнить операцию. Проверьте данные профиля.",
        }
        .into());
    }
    serde_json::from_str(payload.as_deref().unwrap_or_default())
        .map_err(|_| "Модуль просмотра не вернул данные.".into())
}
// Checking GitHub must never hold the playback pipe or the profile lock.
#[tauri::command]
async fn check_update(window: tauri::WebviewWindow) -> Result<String, String> {
    if window.label() != "main" || cfg!(feature = "smoke") {
        return Err("unavailable".into());
    }
    tauri::async_runtime::spawn_blocking(|| {
        let path = env::current_exe()
            .map_err(|e| e.to_string())?
            .with_file_name("engine")
            .join("JokerDBDTracker.exe");
        let output = Command::new(path)
            .arg("--check-update")
            .output()
            .map_err(|e| e.to_string())?;
        if !output.status.success() {
            return Err("unavailable".to_owned());
        }
        String::from_utf8(output.stdout).map_err(|e| e.to_string())
    })
    .await
    .map_err(|e| e.to_string())?
}
#[tauri::command]
async fn tracker(
    window: tauri::WebviewWindow,
    request: Request,
) -> Result<serde_json::Value, String> {
    if window.label() != "main" || !request.valid() {
        return Err("Некорректный запрос".into());
    }

    #[cfg(not(feature = "smoke"))]
    let (root, roaming, local) = {
        let paths = window.app_handle().path();
        let root = paths
            .app_data_dir()
            .map_err(|e| e.to_string())?
            .join("profile");
        let roaming = paths
            .data_dir()
            .map_err(|e| e.to_string())?
            .join("JokerDBDTracker");
        let local = paths
            .local_data_dir()
            .map_err(|e| e.to_string())?
            .join("JokerDBDTracker");
        (root, roaming, local)
    };
    #[cfg(feature = "smoke")]
    let (root, roaming, local) = {
        let fixture = env::current_dir()
            .map_err(|e| e.to_string())?
            .join("artifacts/smoke15");
        (fixture.clone(), fixture.join("data"), fixture.join("local"))
    };
    let result = tauri::async_runtime::spawn_blocking(move || {
        import(&root, &roaming, &local)
            .map_err(|e| format!("Не удалось скопировать профиль. {e}"))?;
        engine(window, &root, request)
    })
    .await;
    result.map_err(|e| e.to_string())?
}
#[cfg(feature = "smoke")]
#[tauri::command]
fn report(app: tauri::AppHandle, result: String) {
    let code = if result == "ready" { 0 } else { 4 };
    let _ = fs::write("artifacts/native15.log", result);
    app.exit(code);
}

fn main() {
    let builder = tauri::Builder::default().on_window_event(|window, event| {
        if let tauri::WindowEvent::CloseRequested { api, .. } = event {
            if matches!(surface(Control::Stop), Ok(true)) {
                api.prevent_close();
                let main = window.clone();
                std::thread::spawn(move || {
                    for _ in 0..100 {
                        std::thread::sleep(std::time::Duration::from_millis(50));
                        if PIPE.lock().map_or(true, |pipe| pipe.is_none()) {
                            break;
                        }
                    }
                    let _ = main.destroy();
                });
            }
        }
    });
    #[cfg(not(feature = "smoke"))]
    let builder = builder.invoke_handler(tauri::generate_handler![tracker, surface, check_update]);
    #[cfg(feature = "smoke")]
    let builder = builder.invoke_handler(tauri::generate_handler![tracker,surface,check_update,report]).setup(|app| {
        let window = app.get_webview_window("main").unwrap();
        let handle = app.handle().clone();
        std::thread::spawn(move || {
            for i in 0..320 {
                std::thread::sleep(std::time::Duration::from_millis(250));
                if !window.is_visible().unwrap_or(false) { handle.exit(7);return;}
                let script = r#"(() => {
                    const report = result => window.__TAURI_INTERNALS__.invoke('report',{result});
                    const el = selector=>document.querySelector(selector);
                    const ready = el('.stage[data-ready=true]');
                    if(el('[role=alert]')) return report(el('[role=alert]').innerText);
                    if(TIMEOUT){
                        if(el('.stagebar button'))el('.stagebar button').click();
                        else report('timeout step '+window.step);
                        return;
                    }
                    const [,id,t]=(window.sample||'').split(':')
                    if(el('.psiEnter')){if(!el('.psiEnter').disabled && el('.hero'))el('.psiEnter').click();return}
                    if(!window.step && el('.hero .primary')){window.step=1;window.since=Date.now();el('.hero .primary').click()}
                    else if(window.step===1 && ready && !window.fxDone){
                      if(!el('.toolPanel')){el('.toolTabs button:nth-child(2)').click();return}
                      const fx=el('[data-fx="1"]');if(!fx)return;
                      const checked=fx.getAttribute('aria-pressed')==='true';
                      if(window.initialFx===undefined){window.initialFx=checked;fx.click();return}
                      if(!window.changed && checked!==window.initialFx){window.changed=true;fx.click();return}
                      if(window.changed && checked===window.initialFx){window.fxDone=true;el('.toolTabs button').click()}
                    }
                    else if(window.step===1 && ready && ((id && Number(t)>=4)||Date.now()-window.since>16000)){
                      window.step=2;window.since=Date.now();window.previous=id;el('.track[aria-current=false]').click()
                    } else if(window.step===2 && ready && ((id && id!==window.previous && Number(t)>=4)||Date.now()-window.since>16000)){
                      window.step=3;el('nav button:nth-child(2)').click()
                    } else if(window.step===3 && el('.floating') && el('.cards article')){
                      window.step=4;el('.floating .stagebar button:first-of-type').click()
                    } else if(window.step===4 && ready && !el('.floating')){
                      window.step=5;el('.stagebar button').click()
                    } else if(window.step===5 && !el('.stage') && el('.cards article')){
                      report(window.previous&&id&&window.previous!==id&&Number(t)>=4?'ready':'window and effects OK; playback not confirmed')
                    }
                })()"#.replace("TIMEOUT", if i>305 {"true"} else {"false"});
                let _ = window.eval(script);
            }
            handle.exit(5);
        });
        Ok(())
    });
    builder
        .run(tauri::generate_context!())
        .expect("JokerDBDTracker startup");
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn ids_and_commands_are_restricted() {
        assert!(valid_id("a-1234567_b"));
        assert!(!valid_id("../12345678"));
        assert!(serde_json::from_str::<Request>(r#"{"Action":"shell"}"#).is_err());
        assert!(
            !serde_json::from_str::<Request>(r#"{"Action":"queue","Queue":[]}"#)
                .unwrap()
                .valid()
        );
        assert!(!serde_json::from_str::<Request>(
            r#"{"Action":"play","Id":"12345678901","Seconds":4294967295}"#
        )
        .unwrap()
        .valid());
    }
    #[test]
    fn profile_commands_are_not_player_sessions() {
        for action in ["settings", "profile", "quests", "logs", "clearlogs", "clearcache"] {
            let req: Request =
                serde_json::from_value(serde_json::json!({"Action":action})).unwrap();
            assert!(req.valid() && !req.interactive());
        }
        for raw in [
            r#"{"Action":"profile","Claim":"unexpected"}"#,
            r#"{"Action":"quests","Options":{}}"#,
            r#"{"Action":"quests","Claim":""}"#,
        ] {
            assert!(!serde_json::from_str::<Request>(raw).unwrap().valid());
        }
    }
    #[test]
    fn surface_commands_are_validated() {
        assert!(Control::Tool {
            name: "Fx1\nstop".into(),
            value: None,
            text: None
        }
        .message()
        .is_err());
        assert_eq!(
            Control::Tool {
                name: "bookmark".into(),
                value: None,
                text: Some("ПСИ\nstop".into())
            }
            .message()
            .unwrap()
            .lines()
            .count(),
            1
        );
        assert!(Control::Switch {
            id: "1234567890\n".into(),
            seconds: None
        }
        .message()
        .is_err());
        assert_eq!(
            Control::Switch {
                id: "abcdefghijk".into(),
                seconds: Some(73)
            }
            .message()
            .unwrap(),
            "switch:abcdefghijk:73"
        );
        assert!(serde_json::from_str::<Control>(r#"{"kind":"area","bounds":[1,2,-3,4]}"#).is_err());
    }
    #[test]
    fn clips_overlay_to_the_native_surface() {
        let control: Control = serde_json::from_str(
            r#"{"kind":"area","bounds":[10,20,600,300],"pane":[440,90,250,195],"crop":700}"#,
        ).unwrap();
        assert_eq!(control.message().unwrap(), "area:[[10,20,600,300],[440,90,250,195],599,null]");
        let control: Control = serde_json::from_str(
            r#"{"kind":"area","bounds":[0,0,800,540]}"#
        ).unwrap();
        assert_eq!(control.message().unwrap(), "area:[[0,0,800,540],null,0,null]");
    }
    #[test]
    fn fullscreen_preserves_the_video_bounds_and_excludes_only_the_button() {
        let control: Control = serde_json::from_str(
            r#"{"kind":"area","bounds":[0,0,2560,1440],"edge":[2542,676,18,88]}"#,
        ).unwrap();
        assert_eq!(control.message().unwrap(), "area:[[0,0,2560,1440],null,0,[2542,676,18,88]]");
    }
    #[test]
    fn import_is_a_snapshot() {
        let dir = env::temp_dir().join(format!("tracker15-test-{}", std::process::id()));
        fs::create_dir(&dir).unwrap();
        let root = dir.join("profile");
        fs::write(dir.join("catalog.json"), "old").unwrap();
        fs::write(dir.join("watch-history.json.bak"), "backup").unwrap();
        import(&root, &dir, &dir).unwrap();
        fs::write(root.join("local/catalog.json"), "new").unwrap();
        import(&root, &dir, &dir).unwrap();
        assert_eq!(
            fs::read_to_string(root.join("local/catalog.json")).unwrap(),
            "new"
        );
        assert_eq!(fs::read_to_string(dir.join("catalog.json")).unwrap(), "old");
        assert_eq!(
            fs::read_to_string(root.join("data/watch-history.json.bak")).unwrap(),
            "backup"
        );
        fs::remove_dir_all(dir).unwrap();
    }
}
