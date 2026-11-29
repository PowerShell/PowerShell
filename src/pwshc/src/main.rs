// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

use std::io;
use std::time::Duration;
use tokio::io::{AsyncRead, AsyncReadExt, AsyncWrite, AsyncWriteExt};
use tokio::time::{Instant, sleep};

const MAXIMUM_PAYLOAD: usize = 16 * 1024 * 1024;
const PIPE_NAME_PREFIX: &str = "ps7_";
const USAGE: &str = "Usage: pwshc -pipe <name> -command <string>";

struct Options {
    pipe: String,
    command: String,
}

fn valid_name(name: &str) -> bool {
    !name.is_empty()
        && name.len() <= 64
        && !name.eq_ignore_ascii_case("anonymous")
        && name
            .bytes()
            .all(|c| c.is_ascii_alphanumeric() || b"._-".contains(&c))
}

fn parse_arguments(args: &[String]) -> Result<Option<Options>, String> {
    if args.len() == 1
        && matches!(
            args[0].to_ascii_lowercase().as_str(),
            "-h" | "-help" | "--help"
        )
    {
        return Ok(None);
    }

    let mut pipe = None;
    let mut command = None;
    let mut index = 0;
    while index < args.len() {
        let destination = match args[index].to_ascii_lowercase().as_str() {
            "-pipe" => &mut pipe,
            "-command" => &mut command,
            argument => return Err(format!("Unknown parameter: {argument}. {USAGE}")),
        };
        if destination.is_some() || index + 1 == args.len() {
            return Err(format!(
                "Specify {} once with a value. {USAGE}",
                args[index]
            ));
        }
        *destination = Some(args[index + 1].clone());
        index += 2;
    }

    let pipe = pipe.ok_or_else(|| format!("-pipe is required. {USAGE}"))?;
    let command = command.ok_or_else(|| format!("-command is required. {USAGE}"))?;
    if !valid_name(&pipe) {
        return Err("Pipe names must contain 1-64 ASCII letters, digits, dots, underscores, or hyphens, excluding 'anonymous'.".into());
    }
    if command.len() > MAXIMUM_PAYLOAD {
        return Err("The command exceeds the 16 MiB UTF-8 limit.".into());
    }
    Ok(Some(Options { pipe, command }))
}

#[cfg(windows)]
async fn connect(name: &str) -> io::Result<tokio::net::windows::named_pipe::NamedPipeClient> {
    use tokio::net::windows::named_pipe::ClientOptions;
    let path = format!(r"\\.\pipe\{PIPE_NAME_PREFIX}{name}");
    let deadline = Instant::now() + Duration::from_secs(10);
    loop {
        match ClientOptions::new().open(&path) {
            Ok(pipe) => return Ok(pipe),
            Err(error)
                if matches!(error.raw_os_error(), Some(2 | 231)) && Instant::now() < deadline =>
            {
                sleep(Duration::from_millis(50)).await;
            }
            Err(error) => return Err(error),
        }
    }
}

#[cfg(unix)]
async fn connect(name: &str) -> io::Result<tokio::net::UnixStream> {
    use std::os::unix::ffi::OsStrExt;
    let path = std::env::temp_dir().join(format!("CoreFxPipe_{PIPE_NAME_PREFIX}{name}"));
    let limit = if cfg!(target_os = "macos") { 104 } else { 108 };
    if path.as_os_str().as_bytes().len() >= limit {
        return Err(io::Error::new(
            io::ErrorKind::InvalidInput,
            "The pipe path exceeds this platform's length limit.",
        ));
    }
    let deadline = Instant::now() + Duration::from_secs(10);
    loop {
        match tokio::net::UnixStream::connect(&path).await {
            Ok(pipe) => return Ok(pipe),
            Err(error)
                if matches!(
                    error.kind(),
                    io::ErrorKind::NotFound | io::ErrorKind::ConnectionRefused
                ) && Instant::now() < deadline =>
            {
                sleep(Duration::from_millis(50)).await;
            }
            Err(error) => return Err(error),
        }
    }
}

async fn write_frame<W: AsyncWrite + Unpin>(
    writer: &mut W,
    kind: u8,
    payload: &[u8],
) -> io::Result<()> {
    if payload.len() > MAXIMUM_PAYLOAD {
        return Err(io::Error::new(
            io::ErrorKind::InvalidInput,
            "Frame too large.",
        ));
    }
    writer.write_u8(kind).await?;
    writer
        .write_all(&(payload.len() as u32).to_le_bytes())
        .await?;
    writer.write_all(payload).await?;
    writer.flush().await
}

async fn read_frame<R: AsyncRead + Unpin>(reader: &mut R) -> io::Result<(u8, Vec<u8>)> {
    let mut header = [0u8; 5];
    reader.read_exact(&mut header).await?;
    let length = u32::from_le_bytes(header[1..].try_into().unwrap()) as usize;
    if length > MAXIMUM_PAYLOAD {
        return Err(io::Error::new(
            io::ErrorKind::InvalidData,
            "Frame too large.",
        ));
    }
    let mut payload = vec![0u8; length];
    reader.read_exact(&mut payload).await?;
    Ok((header[0], payload))
}

async fn receive_output<R: AsyncRead + Unpin>(reader: &mut R) -> io::Result<i32> {
    let mut stdout = tokio::io::stdout();
    let mut stderr = tokio::io::stderr();
    loop {
        let (kind, payload) = read_frame(reader).await?;
        match kind {
            b'O' => {
                stdout.write_all(&payload).await?;
                stdout.flush().await?;
            }
            b'E' => {
                stderr.write_all(&payload).await?;
                stderr.flush().await?;
            }
            b'X' if payload.len() == 4 => {
                return Ok(i32::from_le_bytes(payload.as_slice().try_into().unwrap()));
            }
            _ => {
                return Err(io::Error::new(
                    io::ErrorKind::InvalidData,
                    "Unexpected runspace pipe response.",
                ));
            }
        }
    }
}

async fn run(options: Options) -> io::Result<i32> {
    let pipe = connect(&options.pipe).await?;
    let (mut reader, mut writer) = tokio::io::split(pipe);
    write_frame(&mut writer, b'C', options.command.as_bytes()).await?;

    // Keep signal handling independent of reads: cancelling a partially read
    // frame would lose its boundary and corrupt the response stream.
    let mut cancellation: tokio::task::JoinHandle<io::Result<()>> = tokio::spawn(async move {
        loop {
            tokio::signal::ctrl_c().await?;
            write_frame(&mut writer, b'K', &[]).await?;
        }
    });
    let result = tokio::select! {
        result = receive_output(&mut reader) => result,
        result = &mut cancellation => {
            match result {
                Ok(Err(error)) => Err(error),
                Err(error) => Err(io::Error::other(error)),
                Ok(Ok(())) => Err(io::Error::other("Cancellation listener ended unexpectedly.")),
            }
        }
    };
    cancellation.abort();
    result
}

#[tokio::main(flavor = "current_thread")]
async fn main() {
    let args: Result<Vec<String>, _> = std::env::args_os()
        .skip(1)
        .map(|arg| arg.into_string())
        .collect();
    let options = match args {
        Ok(args) => parse_arguments(&args),
        Err(_) => Err("Parameters must be valid Unicode.".into()),
    };
    let status = match options {
        Ok(None) => {
            println!("{USAGE}");
            0
        }
        Ok(Some(options)) => match run(options).await {
            Ok(status) => status,
            Err(error) => {
                eprintln!("pwshc: {error}");
                1
            }
        },
        Err(error) => {
            eprintln!("pwshc: {error}");
            64
        }
    };
    std::process::exit(status);
}

#[cfg(test)]
mod tests {
    use super::*;

    fn arguments(values: &[&str]) -> Vec<String> {
        values.iter().map(|value| value.to_string()).collect()
    }

    #[test]
    fn parses_command_verbatim() {
        let options = parse_arguments(&arguments(&[
            "-COMMAND",
            "$x = '你好';\n$x",
            "-PIPE",
            "session-1",
        ]))
        .unwrap()
        .unwrap();
        assert_eq!(options.pipe, "session-1");
        assert_eq!(options.command, "$x = '你好';\n$x");
    }

    #[test]
    fn rejects_missing_duplicate_and_invalid_parameters() {
        for values in [
            vec!["-pipe"],
            vec!["-pipe", "session"],
            vec!["-pipe", "session", "-pipe", "again", "-command", "1"],
            vec!["-pipe", "../session", "-command", "1"],
            vec!["-pipe", "anonymous", "-command", "1"],
            vec!["-unknown", "session", "-command", "1"],
        ] {
            assert!(parse_arguments(&arguments(&values)).is_err());
        }
    }

    #[tokio::test]
    async fn reads_fragmented_frames_and_completion() {
        let (mut writer, mut reader) = tokio::io::duplex(1);
        let sending = tokio::spawn(async move {
            write_frame(&mut writer, b'O', "你好".as_bytes())
                .await
                .unwrap();
            write_frame(&mut writer, b'X', &130i32.to_le_bytes())
                .await
                .unwrap();
        });
        assert_eq!(
            read_frame(&mut reader).await.unwrap(),
            (b'O', "你好".as_bytes().to_vec())
        );
        assert_eq!(receive_output(&mut reader).await.unwrap(), 130);
        sending.await.unwrap();
    }

    #[tokio::test]
    async fn rejects_truncated_oversized_and_invalid_responses() {
        let cases = [
            vec![b'O', 3, 0, 0, 0, b'a'],
            vec![b'O', 1, 0, 0, 1],
            vec![b'X', 1, 0, 0, 0, 0],
            vec![b'?', 0, 0, 0, 0],
            vec![],
        ];
        for bytes in cases {
            assert!(receive_output(&mut bytes.as_slice()).await.is_err());
        }
    }
}
