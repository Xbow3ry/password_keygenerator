#![windows_subsystem = "windows"]

use rand::{rngs::OsRng, seq::SliceRandom};
use std::{env, io};

const STANDARD: [&[u8]; 4] = [
    b"abcdefghijklmnopqrstuvwxyz",
    b"ABCDEFGHIJKLMNOPQRSTUVWXYZ",
    b"0123456789",
    b"!@#$%^&*_-+=",
];
const MANUAL: [&[u8]; 4] = [
    b"abcdefghjkmnpqrstuvwxyz",
    b"ABCDEFGHJKMNPQRSTUVWXYZ",
    b"23456789",
    b"!-+=",
];

fn generate_password(length: usize, groups: [&[u8]; 4]) -> String {
    let mut rng = OsRng;
    let all = groups.concat();
    let mut password: Vec<u8> = groups
        .iter()
        .map(|g| *g.choose(&mut rng).unwrap())
        .collect();
    while password.len() < length.max(6) {
        password.push(*all.choose(&mut rng).unwrap());
    }
    password.shuffle(&mut rng);
    String::from_utf8(password).unwrap()
}

fn main() -> io::Result<()> {
    let args: Vec<_> = env::args().skip(1).collect();
    if let [cmd, size, mode] = args.as_slice() {
        if cmd == "--generate" {
            let length = size.parse::<usize>().map_err(io::Error::other)?;
            println!(
                "{}",
                generate_password(length, if mode == "manual" { MANUAL } else { STANDARD })
            );
            return Ok(());
        }
    }
    Ok(())
}
