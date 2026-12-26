//! Everything about the cat himself: the small native program that lives next to this one, the state it shares with us,
//! and the two files in %APPDATA%\CatCursor.

use serde::{Deserialize, Serialize};
use std::io::{BufReader, Read, Write};
use std::os::windows::process::CommandExt;
use std::path::PathBuf;
use std::process::{Child, ChildStdin, ChildStdout, Command, Stdio};
use std::sync::Mutex;
use std::{fs, io, thread, time::Duration};
use windows_sys::Win32::Foundation::{CloseHandle, HANDLE, WAIT_OBJECT_0};
use windows_sys::Win32::System::Threading::{OpenEventW, ResetEvent, SetEvent, WaitForSingleObject, EVENT_MODIFY_STATE};

const SYNCHRONIZE: u32 = 0x0010_0000;
const RUN: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";

fn exe() -> io::Result<PathBuf> {
    Ok(std::env::current_exe()?.with_file_name("CatCursor.exe"))
}

fn folder() -> PathBuf {
    PathBuf::from(std::env::var_os("APPDATA").unwrap_or_default()).join("CatCursor")
}

/// Writes next to the file and then swaps, because the cat may be reading it right now.
fn replace(name: &str, text: &str) -> io::Result<()> {
    let to = folder().join(name);
    let new = to.with_extension("new");
    fs::create_dir_all(folder())?;
    fs::write(&new, text)?;
    fs::rename(new, to)
}

// ---- on and off ----

/// The event he creates while he runs: set means the normal pointer is in use.
struct Paused(HANDLE);

impl Paused {
    fn open() -> Option<Self> {
        let name: Vec<u16> = "Local\\CatCursor.Paused\0".encode_utf16().collect();
        let handle = unsafe { OpenEventW(EVENT_MODIFY_STATE | SYNCHRONIZE, 0, name.as_ptr()) };
        (!handle.is_null()).then_some(Self(handle))
    }
    fn get(&self) -> bool {
        unsafe { WaitForSingleObject(self.0, 0) == WAIT_OBJECT_0 }
    }
    fn set(&self, on: bool) {
        unsafe { if on { SetEvent(self.0) } else { ResetEvent(self.0) } };
    }
}

impl Drop for Paused {
    fn drop(&mut self) {
        unsafe { CloseHandle(self.0) };
    }
}

pub fn is_on() -> bool {
    Paused::open().is_some_and(|p| !p.get())
}

pub fn set_on(on: bool) -> io::Result<()> {
    if let Some(paused) = Paused::open() {
        paused.set(!on);
        return Ok(());
    }
    if !on {
        return Ok(());
    }
    Command::new(exe()?).spawn()?;
    for _ in 0..60 {
        thread::sleep(Duration::from_millis(50));
        if is_on() {
            return Ok(());
        }
    }
    Err(io::Error::new(io::ErrorKind::TimedOut, "the cat did not start"))
}

/// Ends him and puts the normal pointers back, whatever state things are in.
pub fn restore() -> io::Result<()> {
    Command::new(exe()?).arg("--quit").status()?;
    for _ in 0..40 {
        if Paused::open().is_none() {
            break;
        }
        thread::sleep(Duration::from_millis(50));
    }
    Command::new(exe()?).arg("--restore").status().map(drop)
}

// ---- settings ----

pub fn look() -> String {
    fs::read_to_string(folder().join("settings.txt")).unwrap_or_default()
}

/// Takes "size=1;tip=arrow;..." from the page. The cat checks every value when he reads it, so only the shape matters here.
pub fn save_look(look: &str) -> io::Result<()> {
    let fine = |c: char| c.is_ascii_alphanumeric() || "=.;#-".contains(c);
    if look.len() > 1000 || !look.chars().all(fine) {
        return Err(io::ErrorKind::InvalidInput.into());
    }
    replace("settings.txt", &(look.replace(';', "\n") + "\n"))
}

pub fn startup() -> bool {
    windows_registry::CURRENT_USER.open(RUN).is_ok_and(|k| k.get_string("CatCursor").is_ok())
}

pub fn set_startup(on: bool) -> Result<(), String> {
    let key = windows_registry::CURRENT_USER.create(RUN).map_err(|e| e.to_string())?;
    if on {
        let exe = exe().map_err(|e| e.to_string())?;
        key.set_string("CatCursor", format!("\"{}\"", exe.display())).map_err(|e| e.to_string())
    } else if startup() {
        key.remove_value("CatCursor").map_err(|e| e.to_string())
    } else {
        Ok(())
    }
}

/// What the app remembers between visits.
#[derive(Default, Serialize, Deserialize)]
#[serde(default)]
pub struct Memory {
    pub welcomed: bool,
    pub version: String,
}

impl Memory {
    pub fn load() -> Self {
        fs::read_to_string(folder().join("app.json")).ok().and_then(|t| serde_json::from_str(&t).ok()).unwrap_or_default()
    }
    pub fn save(&self) -> io::Result<()> {
        replace("app.json", &serde_json::to_string(self)?)
    }
}

// ---- pictures ----

/// A second copy of the cat program that only draws: a request per line goes in, a length and a picture come out.
#[derive(Default)]
pub struct Painter(Mutex<Option<Pipe>>);

struct Pipe {
    child: Child,
    to: ChildStdin,
    from: BufReader<ChildStdout>,
}

impl Pipe {
    fn open() -> io::Result<Self> {
        const NO_WINDOW: u32 = 0x0800_0000;
        let mut child = Command::new(exe()?).arg("--render").stdin(Stdio::piped()).stdout(Stdio::piped()).creation_flags(NO_WINDOW).spawn()?;
        let to = child.stdin.take().ok_or(io::ErrorKind::BrokenPipe)?;
        let from = BufReader::new(child.stdout.take().ok_or(io::ErrorKind::BrokenPipe)?);
        Ok(Self { child, to, from })
    }
    fn ask(&mut self, line: &str) -> io::Result<Vec<u8>> {
        self.to.write_all(format!("{line}\n").as_bytes())?;
        let mut size = [0; 4];
        self.from.read_exact(&mut size)?;
        let mut data = vec![0; u32::from_le_bytes(size) as usize];
        self.from.read_exact(&mut data)?;
        Ok(data)
    }
}

impl Drop for Pipe {
    fn drop(&mut self) {
        let _ = self.child.kill();
        let _ = self.child.wait();
    }
}

impl Painter {
    pub fn ask(&self, line: &str) -> io::Result<Vec<u8>> {
        if line.contains(['\n', '\r']) {
            return Err(io::ErrorKind::InvalidInput.into());
        }
        let mut slot = self.0.lock().unwrap_or_else(|e| e.into_inner());
        if slot.is_none() {
            *slot = Some(Pipe::open()?);
        }
        let answer = slot.as_mut().map_or(Err(io::ErrorKind::BrokenPipe.into()), |p| p.ask(line));
        if answer.is_err() {
            *slot = None; // start afresh next time
        }
        answer
    }
    pub fn close(&self) {
        self.0.lock().unwrap_or_else(|e| e.into_inner()).take();
    }
}
