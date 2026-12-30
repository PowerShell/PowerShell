-- Dot Shell bundled Neovim: zero-config, no plugin manager, no runtime downloads.

vim.g.mapleader = " "
vim.g.maplocalleader = " "

vim.opt.number = true
vim.opt.relativenumber = true
vim.opt.expandtab = true
vim.opt.shiftwidth = 2
vim.opt.tabstop = 2
vim.opt.softtabstop = 2
vim.opt.smartindent = true
vim.opt.ignorecase = true
vim.opt.smartcase = true
vim.opt.clipboard = "unnamedplus"
vim.opt.signcolumn = "yes"
vim.opt.splitright = true
vim.opt.splitbelow = true
vim.opt.termguicolors = true
vim.opt.undofile = true
vim.opt.updatetime = 250
vim.opt.scrolloff = 4
vim.opt.wrap = false
vim.opt.mouse = "a"
vim.opt.completeopt = { "menu", "menuone", "noselect" }

local state_home = vim.env.XDG_STATE_HOME
if state_home == nil or state_home == "" then
  state_home = (vim.env.HOME or ".") .. "/.local/state"
end
local undo_dir = state_home .. "/dotshell/editor/undo"
vim.fn.mkdir(undo_dir, "p")
vim.opt.undodir = undo_dir

local function executable(name)
  return vim.fn.executable(name) == 1
end

local function map(mode, lhs, rhs, desc)
  vim.keymap.set(mode, lhs, rhs, { silent = true, desc = desc })
end

-- Treesitter: support both classic nvim-treesitter.configs and Neovim 0.11+ start().
do
  local ok, configs = pcall(require, "nvim-treesitter.configs")
  if ok then
    configs.setup({
      highlight = { enable = true },
      indent = { enable = true },
      auto_install = false,
    })
  else
    vim.api.nvim_create_autocmd("FileType", {
      callback = function()
        pcall(vim.treesitter.start)
      end,
    })
  end
end

pcall(function()
  require("gitsigns").setup()
end)

pcall(function()
  require("nvim-web-devicons").setup()
end)

pcall(function()
  require("neo-tree").setup({
    close_if_last_window = true,
    popup_border_style = "rounded",
    filesystem = {
      follow_current_file = { enabled = true },
      hijack_netrw_behavior = "open_current",
      filtered_items = {
        hide_dotfiles = false,
        hide_gitignored = false,
      },
    },
  })
end)

pcall(function()
  require("telescope").setup({
    defaults = {
      file_ignore_patterns = { "^%.git/" },
    },
  })
  pcall(function()
    require("telescope").load_extension("fzf")
  end)
end)

local format_on_save = vim.env.DOTSHELL_EDITOR_FORMAT_ON_SAVE ~= "0"
pcall(function()
  require("conform").setup({
    formatters_by_ft = {
      nix = { "nixfmt" },
      sh = { "shfmt" },
      bash = { "shfmt" },
      lua = { "stylua" },
      json = { "prettier" },
      yaml = { "prettier" },
      markdown = { "prettier" },
      javascript = { "prettier" },
      javascriptreact = { "prettier" },
      typescript = { "prettier" },
      typescriptreact = { "prettier" },
      scala = { "scalafmt" },
      cs = { "csharpier" },
    },
    formatters = {
      shfmt = { prepend_args = { "-i", "2" } },
    },
    default_format_opts = { lsp_format = "fallback" },
    format_on_save = format_on_save and { timeout_ms = 800, lsp_format = "fallback" } or nil,
  })
end)

-- nvim-lspconfig registers defaults for vim.lsp.config / vim.lsp.enable.
pcall(require, "lspconfig")

local function enable_server(name, commands)
  for _, command in ipairs(commands) do
    if executable(command) then
      vim.lsp.enable(name)
      return true
    end
  end
  return false
end

if not enable_server("nixd", { "nixd" }) then
  enable_server("nil_ls", { "nil" })
end
enable_server("lua_ls", { "lua-language-server" })
enable_server("bashls", { "bash-language-server" })
enable_server("metals", { "metals" })
enable_server("omnisharp", { "omnisharp", "OmniSharp" })
enable_server("csharp_ls", { "csharp-ls" })
if not enable_server("vtsls", { "vtsls" }) then
  enable_server("ts_ls", { "typescript-language-server" })
end
enable_server("pyright", { "pyright", "basedpyright-langserver", "basedpyright" })
enable_server("jsonls", { "vscode-json-language-server" })
enable_server("yamlls", { "yaml-language-server" })

vim.api.nvim_create_autocmd("LspAttach", {
  callback = function(event)
    local opts = { buffer = event.buf, silent = true }
    vim.keymap.set("n", "gd", vim.lsp.buf.definition, opts)
    vim.keymap.set("n", "gr", vim.lsp.buf.references, opts)
    vim.keymap.set("n", "K", vim.lsp.buf.hover, opts)
    vim.keymap.set("n", "<leader>rn", vim.lsp.buf.rename, opts)
    vim.keymap.set("n", "<leader>ca", vim.lsp.buf.code_action, opts)
    vim.keymap.set("n", "[d", vim.diagnostic.goto_prev, opts)
    vim.keymap.set("n", "]d", vim.diagnostic.goto_next, opts)
  end,
})

map("n", "<leader>e", function()
  vim.cmd("Neotree toggle")
end, "Toggle file explorer")

map("n", "<leader>ff", function()
  require("telescope.builtin").find_files()
end, "Find files")
map("n", "<leader>fg", function()
  require("telescope.builtin").live_grep()
end, "Live grep")
map("n", "<leader>fb", function()
  require("telescope.builtin").buffers()
end, "Buffers")
map("n", "<leader>fs", function()
  require("telescope.builtin").lsp_document_symbols()
end, "Document symbols")
map("n", "<leader>f", function()
  local ok, conform = pcall(require, "conform")
  if ok then
    conform.format({ async = true, lsp_format = "fallback" })
  else
    vim.lsp.buf.format({ async = true })
  end
end, "Format buffer")

vim.api.nvim_create_autocmd("VimEnter", {
  callback = function()
    if vim.env.DOTSHELL_EDITOR_NO_TREE == "1" then
      return
    end
    local arg = vim.fn.argv(0)
    if type(arg) == "string" and arg ~= "" and vim.fn.isdirectory(arg) == 1 then
      pcall(vim.cmd, "Neotree show dir=" .. vim.fn.fnameescape(arg))
    end
  end,
})

local function expand_home(path)
  if path == nil or path == "" then
    return path
  end
  if path:sub(1, 2) == "~/" then
    return (vim.env.HOME or ".") .. path:sub(2)
  end
  return path
end

local org_dir = expand_home(vim.env.DOTSHELL_ORG_DIR)
if org_dir == nil or org_dir == "" then
  org_dir = (vim.env.HOME or ".") .. "/org"
end
local org_inbox = vim.env.DOTSHELL_ORG_INBOX
if org_inbox ~= nil then
  org_inbox = org_inbox:gsub("%$DOTSHELL_ORG_DIR", org_dir)
end
org_inbox = expand_home(org_inbox)
if org_inbox == nil or org_inbox == "" then
  org_inbox = org_dir .. "/inbox.org"
end

local function org_todo_keywords()
  local spec = vim.env.DOTSHELL_ORG_TODO_KEYWORDS
  if spec == nil or spec == "" then
    spec = "TODO IN-PROGRESS WAITING | DONE CANCELED"
  end
  local keywords = {}
  for token in string.gmatch(spec, "%S+") do
    table.insert(keywords, token)
  end
  return keywords
end

pcall(function()
  vim.fn.mkdir(org_dir, "p")
  require("orgmode").setup({
    org_agenda_files = { org_dir .. "/**/*" },
    org_default_notes_file = org_inbox,
    org_todo_keywords = org_todo_keywords(),
    mappings = {
      global = {
        org_agenda = "<leader>oa",
        org_capture = "<leader>oc",
      },
    },
  })
end)

local extra = vim.env.DOTSHELL_EDITOR_EXTRA_LUA
if extra ~= nil and extra ~= "" and vim.fn.filereadable(extra) == 1 then
  dofile(extra)
end
