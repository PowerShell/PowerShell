# Runspace pipe client

Build with `cargo build --release --manifest-path src/pwshc/Cargo.toml`.
The executable is `src/pwshc/target/release/pwshc.exe` on Windows and
`src/pwshc/target/release/pwshc` on Linux/macOS. Rust and Cargo are required only
to build the client; the PowerShell build does not require Rust.

Start a server with `pwsh -RunspacePipe mysession` (or `pwsh -rp mysession`).
Then run `pwshc -pipe mysession -command '$x = 42; $x'`.
Both server and client automatically prepend `ps7_` to the given name:
`-rp test` and `-pipe test` use the OS pipe name `ps7_test`.
Pass the same unprefixed name to both programs.
Subsequent invocations use the same runspace, including variables, functions,
and the current directory. One client command runs at a time; other clients
wait for the pipe. The client waits up to ten seconds to connect to a missing
or busy Windows pipe. Unix connections may queue while another command runs.
Pipe names share the OS namespace with other applications. If a name is already
in use or cannot be created, the server reports the name and OS error and exits
with code 70 instead of crashing. Use a different name; an existing server is
not replaced or disconnected.

`-RunspacePipe` implies `-NoLogo -NoProfile -NoExit -NonInteractive`.
Prompting commands fail; client standard input is not forwarded. It cannot be
combined with startup commands/files, interactive mode, other server modes, or
XML input/output formats. Output uses normal PowerShell text formatting.
Success output goes to client standard output and error output to standard
error. An error, failed command, or transport failure gives a nonzero client
exit code. Ctrl+C cancels the active pipeline and returns exit code 130 without
ending the server. Disconnecting a client also cancels its command. Only a
command invoking PowerShell's `exit` ends the server; `exit N` returns N to
the client and becomes the server's exit code.

The pipe permits only the server's OS user. Connecting grants arbitrary command
execution as the server, so do not run a server with privileges you would not
grant to that user's other processes. Names contain 1-64 ASCII letters, digits,
dots, underscores, or hyphens, excluding `anonymous`. On Unix the complete
socket path, including the prefix, must fit the platform's length limit.
Windows uses `\\.\pipe\ps7_NAME`;
Linux and macOS use .NET's Unix socket path, `CoreFxPipe_ps7_NAME` in the temporary
directory. Server and client must use the same temporary directory.

## Wire protocol

Each frame has a one-byte type, a four-byte little-endian unsigned payload
length, then that many bytes (maximum 16 MiB). Each connection accepts exactly
one `C` frame containing the UTF-8 command. While running, the client may send
empty `K` frames to cancel. The server sends `O` (stdout bytes), `E` (stderr
bytes), and finally `X` (a four-byte little-endian signed exit code). Output
frames can split UTF-8 characters; clients must preserve bytes across frames.
EOF without `X` is a transport failure, not successful completion. Disconnects
and malformed frames do not terminate the server.

Run client tests with `cargo test --manifest-path src/pwshc/Cargo.toml`.
For the client/server integration test, set `PWSH_RUNSPACE_PIPE_TEST_EXE` to
the path of a built `pwsh`, then run
`cargo test --manifest-path src/pwshc/Cargo.toml --test runspace_pipe -- --ignored`.
