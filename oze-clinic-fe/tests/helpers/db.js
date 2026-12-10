import { execFileSync } from "node:child_process";

// Pre-conditions the screens cannot make (sessions of a treatment plan booked for today) and the clean-up after a run,
// straight in the local SQL Server of the BE (Windows sign-in). SQLCMD_SERVER / SQLCMD_DATABASE override the defaults.
const SERVER = process.env.SQLCMD_SERVER ?? "(local)";
const DATABASE = process.env.SQLCMD_DATABASE ?? "OzeDatabase";

// Rows of the first result set, columns split by "|"
export const sql = (query) => {
    const out = execFileSync("sqlcmd", ["-S", SERVER, "-d", DATABASE, "-E", "-I", "-W", "-h", "-1", "-s", "|", "-f", "65001", "-b", "-Q", `SET NOCOUNT ON; ${query}`], {
        encoding: "utf8",
    });
    return out
        .split(/\r?\n/)
        .map((line) => line.trim())
        .filter(Boolean)
        .map((line) => line.split("|"));
};

export const sqlValue = (query) => sql(query)[0]?.[0];
