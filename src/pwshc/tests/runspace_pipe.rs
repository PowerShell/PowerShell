// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

use std::io::Read;
use std::process::{Child, Command, Output, Stdio};
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};

struct Server(Child);

impl Drop for Server {
    fn drop(&mut self) {
        if self.0.try_wait().expect("Read server state").is_none() {
            self.0.kill().expect("Stop test server");
            self.0.wait().expect("Reap test server");
        }
    }
}

fn invoke(pipe: &str, command: &str) -> Output {
    let child = Command::new(env!("CARGO_BIN_EXE_pwshc"))
        .args(["-pipe", pipe, "-command", command])
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .spawn()
        .expect("Start pwshc");
    let mut child = Server(child);
    let deadline = Instant::now() + Duration::from_secs(20);
    while child.0.try_wait().expect("Read client state").is_none() {
        assert!(Instant::now() < deadline, "pwshc timed out");
        std::thread::sleep(Duration::from_millis(20));
    }
    let status = child.0.wait().expect("Wait for client");
    let mut stdout = Vec::new();
    let mut stderr = Vec::new();
    child
        .0
        .stdout
        .take()
        .unwrap()
        .read_to_end(&mut stdout)
        .unwrap();
    child
        .0
        .stderr
        .take()
        .unwrap()
        .read_to_end(&mut stderr)
        .unwrap();
    Output {
        status,
        stdout,
        stderr,
    }
}

#[test]
#[ignore = "Set PWSH_RUNSPACE_PIPE_TEST_EXE to a built pwsh and run with --ignored"]
fn preserves_state_separates_streams_and_exits_on_request() {
    let pwsh = std::env::var_os("PWSH_RUNSPACE_PIPE_TEST_EXE")
        .expect("PWSH_RUNSPACE_PIPE_TEST_EXE must point to a built pwsh");
    let unique = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap()
        .as_nanos();
    let pipe = format!("pwshc-test-{unique}");
    let mut server = Server(
        Command::new(pwsh)
            .args(["-rp", &pipe])
            .stdin(Stdio::null())
            .stdout(Stdio::null())
            .stderr(Stdio::null())
            .spawn()
            .expect("Start pipe server"),
    );
    let result = invoke(
        &pipe,
        "$value = 41;\nfunction Get-PipeValue { $value + 1 }; Get-PipeValue",
    );
    assert!(result.status.success(), "{:?}", result.stderr);
    assert_eq!(String::from_utf8(result.stdout).unwrap().trim(), "42");
    let result = invoke(&pipe, "Write-Error 'client-error'; Get-PipeValue");
    assert!(!result.status.success());
    assert_eq!(String::from_utf8(result.stdout).unwrap().trim(), "42");
    assert!(
        String::from_utf8(result.stderr)
            .unwrap()
            .contains("client-error")
    );
    assert!(server.0.try_wait().unwrap().is_none());
    let result = invoke(&pipe, "'\u{4f60}\u{597d}'");
    assert!(result.status.success());
    assert_eq!(
        String::from_utf8(result.stdout).unwrap().trim(),
        "\u{4f60}\u{597d}"
    );
    let result = invoke(&pipe, "exit 7");
    assert_eq!(result.status.code(), Some(7));
    let deadline = Instant::now() + Duration::from_secs(10);
    while server.0.try_wait().unwrap().is_none() {
        assert!(Instant::now() < deadline, "Server did not exit");
        std::thread::sleep(Duration::from_millis(20));
    }
    assert_eq!(server.0.try_wait().unwrap().unwrap().code(), Some(7));
}
