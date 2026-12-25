//! The app around the cat: one window, and updates that install themselves. The cat is his own small program, so this one
//! can close completely when its window does. He calls it once an hour with `--update`, which never opens a window.
#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod cat;

use serde::Serialize;
use std::sync::atomic::{AtomicBool, Ordering::Relaxed};
use std::{thread, time::Duration};
use tauri::http::{header, Request, Response, StatusCode};
use tauri::{ipc::Channel, AppHandle, Emitter, Manager, RunEvent, State, WebviewUrl, WebviewWindowBuilder};
use tauri_plugin_updater::{Update, UpdaterExt};

type Answer<T> = Result<T, String>;

fn text(e: impl std::fmt::Display) -> String {
    e.to_string()
}

/// True while an update is being installed, so the page and the hourly check cannot both do it.
#[derive(Default)]
struct Installing(AtomicBool);

#[derive(Serialize)]
struct Info {
    version: String,
    welcomed: bool,
    updated: bool,
    on: bool,
    startup: bool,
    look: String,
}

#[tauri::command]
fn info(app: AppHandle) -> Info {
    let version = app.package_info().version.to_string();
    let mut memory = cat::Memory::load();
    let updated = memory.version != version;
    let first = memory.version.is_empty();
    if updated {
        memory.version = version.clone();
        let _ = memory.save();
    }
    Info { version, welcomed: memory.welcomed, updated: updated && !first, on: cat::is_on(), startup: cat::startup(), look: cat::look() }
}

#[tauri::command]
fn save(look: String) -> Answer<()> {
    cat::save_look(&look).map_err(text)
}

#[tauri::command(async)]
fn set_on(on: bool) -> Answer<()> {
    cat::set_on(on).map_err(text)
}

#[tauri::command]
fn set_startup(on: bool) -> Answer<()> {
    cat::set_startup(on)
}

#[tauri::command]
fn welcomed() -> Answer<()> {
    let mut memory = cat::Memory::load();
    memory.welcomed = true;
    memory.save().map_err(text)
}

#[tauri::command(async)]
fn restore() -> Answer<()> {
    cat::restore().map_err(text)
}

/// The page has drawn itself, so the window can appear without a white flash.
#[tauri::command]
fn ready(app: AppHandle) {
    if let Some(w) = app.get_webview_window("main") {
        let _ = w.show().and_then(|_| w.set_focus());
    }
}

// ---- updates ----

async fn newer(app: &AppHandle) -> Answer<Option<Update>> {
    let before = app.clone();
    let updater = app.updater_builder().timeout(Duration::from_secs(20)).on_before_exit(move || before.state::<cat::Painter>().close());
    updater.build().map_err(text)?.check().await.map_err(text)
}

/// Downloads, checks the signature, and hands over to the installer, which ends this program and starts the new one.
async fn upgrade(app: &AppHandle, update: Update, progress: impl Fn(f64)) -> Answer<()> {
    if app.state::<Installing>().0.swap(true, Relaxed) {
        return Err("already installing".into());
    }
    let mut got = 0;
    let done = update.download_and_install(|n, all| { got += n; if let Some(all) = all { progress(got as f64 / all as f64) } }, || {}).await;
    app.state::<Installing>().0.store(false, Relaxed);
    done.map_err(text)
}

#[tauri::command]
async fn check(app: AppHandle) -> Answer<Option<String>> {
    if cfg!(debug_assertions) {
        return Ok(None);
    }
    Ok(newer(&app).await?.map(|u| u.version))
}

#[tauri::command]
async fn install(app: AppHandle, progress: Channel<f64>) -> Answer<()> {
    match newer(&app).await? {
        Some(update) => upgrade(&app, update, |p| { let _ = progress.send(p); }).await,
        None => Err("no update".into()),
    }
}

// ---- windows ----

fn open(app: &AppHandle) {
    if let Some(w) = app.get_webview_window("main") {
        let _ = w.unminimize().and_then(|_| w.show()).and_then(|_| w.set_focus());
        return;
    }
    let window = WebviewWindowBuilder::new(app, "main", WebviewUrl::default())
        .title("Cat Cursor")
        .inner_size(1080., 700.)
        .min_inner_size(900., 600.)
        .center()
        .decorations(false)
        .shadow(true)
        .visible(false)
        .background_color(tauri::window::Color(237, 243, 244, 255))
        .build();
    if let Ok(window) = window {
        // never leave someone waiting for a window that failed to report back
        thread::spawn(move || { thread::sleep(Duration::from_secs(4)); let _ = window.show(); });
    }
}

/// `cat://` answers the page's requests for pictures.
fn picture(painter: State<cat::Painter>, request: &Request<Vec<u8>>) -> Response<Vec<u8>> {
    let uri = request.uri();
    let (kind, answer) = match uri.path() {
        "/clips" => ("application/json", painter.ask("clips")),
        _ => ("image/png", painter.ask(uri.query().unwrap_or_default())),
    };
    let (status, body) = match answer {
        Ok(body) if !body.is_empty() => (StatusCode::OK, body),
        _ => (StatusCode::NOT_FOUND, Vec::new()),
    };
    let mut response = Response::new(body);
    *response.status_mut() = status;
    response.headers_mut().insert(header::CONTENT_TYPE, header::HeaderValue::from_static(kind));
    response.headers_mut().insert(header::ACCESS_CONTROL_ALLOW_ORIGIN, header::HeaderValue::from_static("http://tauri.localhost"));
    response
}

fn main() {
    let quiet = std::env::args().any(|a| a == "--update");
    let app = tauri::Builder::default()
        .plugin(tauri_plugin_single_instance::init(|app, args, _| {
            // a second start: either someone wants the window, or it is the hourly check while the window is open
            if args.iter().any(|a| a == "--update") { let _ = app.emit("check", ()); } else { open(app); }
        }))
        .plugin(tauri_plugin_updater::Builder::new().build())
        .manage(cat::Painter::default())
        .manage(Installing::default())
        .register_asynchronous_uri_scheme_protocol("cat", |context, request, responder| {
            let app = context.app_handle().clone();
            thread::spawn(move || responder.respond(picture(app.state(), &request)));
        })
        .invoke_handler(tauri::generate_handler![info, save, set_on, set_startup, welcomed, restore, ready, check, install])
        .setup(move |app| {
            let app = app.handle().clone();
            if !quiet {
                open(&app);
                return Ok(());
            }
            tauri::async_runtime::spawn(async move {
                if let Ok(Some(update)) = newer(&app).await {
                    let _ = upgrade(&app, update, |_| {}).await;
                }
                if app.webview_windows().is_empty() {
                    app.exit(0);
                }
            });
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("the app could not start");
    app.run(|app, event| {
        if let RunEvent::Exit = event {
            app.state::<cat::Painter>().close();
        }
    });
}
