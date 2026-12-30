# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.
#
# DotDeploy flake library: Colmena-style fleet metadata, deploy-rs activation
# helpers, out-of-store keys, and nixos-anywhere install metadata.
{ lib }:

let
  defaultMeta = {
    sshUser = "root";
    sshOpts = [ ];
    buildOnTarget = false;
    magicRollback = true;
    autoRollback = true;
    confirmTimeout = 30;
    activationTimeout = 240;
    allowLocalDeployment = false;
  };

  asString = value:
    if value == null then null
    else if builtins.isString value then value
    else if lib.isDerivation value then "${value}"
    else if builtins.isPath value then "${value}"
    else builtins.toString value;

  requireExactlyOneKeySource = name: key:
    let
      sources = lib.filter (attr: key ? ${attr} && key.${attr} != null) [ "keyFile" "keyCommand" "text" ];
    in
    if builtins.length sources == 1 then
      builtins.head sources
    else
      throw "dotDeploy.keys.${name} must set exactly one of keyFile, keyCommand, or text";

  normalizeKey = name: key:
    let
      source = requireExactlyOneKeySource name key;
    in
    {
      inherit name;
      inherit source;
      destDir = key.destDir or "/run/keys";
      user = key.user or "root";
      group = key.group or "root";
      permissions = key.permissions or "0400";
      uploadAt = key.uploadAt or "pre-activation";
      restartUnits = key.restartUnits or [ ];
      keyFile = if source == "keyFile" then asString key.keyFile else null;
      keyCommand = if source == "keyCommand" then key.keyCommand else null;
      text = if source == "text" then key.text else null;
      hasText = source == "text";
    };

  normalizeProfile = defaults: node: name: profile:
    let
      pathValue = profile.path or (throw "dotDeploy profile '${name}' requires path");
      pathString =
        if builtins.isAttrs pathValue && pathValue ? path then asString pathValue.path
        else asString pathValue;
      activateScript =
        if builtins.isAttrs pathValue && pathValue ? activateScript then pathValue.activateScript
        else profile.activateScript or null;
      profileType =
        if builtins.isAttrs pathValue && pathValue ? type then pathValue.type
        else profile.type or (if name == "system" then "nixos" else "custom");
    in
    {
      inherit name;
      type = profileType;
      profilePath = profile.profilePath or (
        if name == "system" then "/nix/var/nix/profiles/system"
        else "/nix/var/nix/profiles/per-user/${profile.user or node.sshUser or defaults.sshUser}/${name}"
      );
      user = profile.user or (if name == "system" then "root" else (node.sshUser or defaults.sshUser));
      path = pathString;
      activateScript = activateScript;
      magicRollback = profile.magicRollback or node.magicRollback or defaults.magicRollback;
      autoRollback = profile.autoRollback or node.autoRollback or defaults.autoRollback;
      confirmTimeout = profile.confirmTimeout or node.confirmTimeout or defaults.confirmTimeout;
      activationTimeout = profile.activationTimeout or node.activationTimeout or defaults.activationTimeout;
    };

  defaultSystemProfile = name: node: {
    user = "root";
    profilePath = "/nix/var/nix/profiles/system";
    path = node.system or (throw "dotDeploy.nodes.${name} needs profiles.system.path or a system attribute");
  };

  normalizeInstall = install:
    if install == null then null
    else {
      diskoConfig = if install ? diskoConfig then asString install.diskoConfig else null;
      diskoMode = install.diskoMode or "format,mount";
      kexecUrl = install.kexecUrl or null;
      extraFiles = if install ? extraFiles then asString install.extraFiles else null;
      hardwareConfigPath = install.hardwareConfigPath or null;
    };

  normalizeNode = defaults: name: node:
    let
      sshUser = node.sshUser or defaults.sshUser;
      profilesInput =
        if node ? profiles then node.profiles
        else { system = defaultSystemProfile name node; };
    in
    {
      inherit name;
      hostname = node.hostname or name;
      tags = node.tags or [ ];
      inherit sshUser;
      sshPort = node.sshPort or 22;
      sshOpts = node.sshOpts or defaults.sshOpts;
      buildOnTarget = node.buildOnTarget or defaults.buildOnTarget;
      substituters = node.substituters or [ ];
      magicRollback = node.magicRollback or defaults.magicRollback;
      autoRollback = node.autoRollback or defaults.autoRollback;
      confirmTimeout = node.confirmTimeout or defaults.confirmTimeout;
      activationTimeout = node.activationTimeout or defaults.activationTimeout;
      allowLocalDeployment = node.allowLocalDeployment or defaults.allowLocalDeployment;
      profiles = lib.mapAttrs (normalizeProfile defaults (node // { inherit sshUser; })) profilesInput;
      keys = lib.mapAttrs normalizeKey (node.keys or { });
      install = normalizeInstall (node.install or null);
    };

  activateNixos = configuration:
    let
      toplevel =
        if configuration ? config && configuration.config ? system && configuration.config.system ? build then
          configuration.config.system.build.toplevel
        else if configuration ? system && configuration.system ? build then
          configuration.system.build.toplevel
        else if lib.isDerivation configuration then
          configuration
        else
          throw "lib.activate.nixos expects a NixOS configuration or a system toplevel derivation";
    in
    {
      type = "nixos";
      path = toplevel;
      activateScript = "./bin/switch-to-configuration";
    };

  activateCustom = pkg: script: {
    type = "custom";
    path = pkg;
    activateScript = script;
  };

  colmenaNode = name: node:
    let
      deployment = node.deployment or (node.config.deployment or { });
      keys = deployment.keys or { };
      targetHost = deployment.targetHost or name;
    in
    {
      hostname = targetHost;
      tags = deployment.tags or [ ];
      sshUser = deployment.targetUser or "root";
      sshPort = deployment.targetPort or 22;
      sshOpts = deployment.sshOptions or [ ];
      buildOnTarget = (deployment.buildOnTarget or false);
      profiles.system = {
        user = "root";
        profilePath = "/nix/var/nix/profiles/system";
        path = activateNixos node;
      };
      keys = lib.mapAttrs (_keyName: key:
        {
          destDir = key.destDir or "/run/keys";
          user = key.user or "root";
          group = key.group or "root";
          permissions = key.permissions or "0400";
          uploadAt = "pre-activation";
          restartUnits = [ ];
        }
        // lib.optionalAttrs (key ? keyFile) { keyFile = key.keyFile; }
        // lib.optionalAttrs (key ? keyCommand) { keyCommand = key.keyCommand; }
        // lib.optionalAttrs (key ? text) { text = key.text; }
        // lib.optionalAttrs (!(key ? keyFile) && !(key ? keyCommand) && !(key ? text)) {
          keyFile = throw "Colmena key is missing keyFile, keyCommand, and text";
        }
      ) keys;
    };

  fromColmena = hive:
    let
      hiveNodes = hive.nodes or hive;
      meta = defaultMeta // (hive.meta or { }) // {
        sshUser = (hive.meta.sshUser or hive.meta.defaultTargetUser or defaultMeta.sshUser);
      };
    in
    dotDeploy {
      defaults = meta;
      nodes = lib.mapAttrs colmenaNode hiveNodes;
    };

  dotDeploy = { defaults ? { }, nodes }:
    let
      mergedDefaults = defaultMeta // defaults;
    in
    {
      meta.defaults = mergedDefaults;
      nodes = lib.mapAttrs (normalizeNode mergedDefaults) nodes;
    };
in
{
  inherit dotDeploy fromColmena defaultMeta;
  activate = {
    nixos = activateNixos;
    custom = activateCustom;
  };
}
