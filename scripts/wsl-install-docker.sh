#!/usr/bin/env bash
# Install Docker Engine (not Docker Desktop) inside a WSL2 Ubuntu distro.
# Follows Docker's official apt-repository method: https://docs.docker.com/engine/install/ubuntu/
# Installs into the distro only: packages under /usr, images and volumes under /var/lib/docker.
# Run inside Ubuntu:  bash scripts/wsl-install-docker.sh   (asks for your sudo password)
set -euo pipefail

if ! grep -qi microsoft /proc/version; then
  echo "This script is meant for WSL. Aborting." >&2; exit 1
fi

# Docker Engine needs systemd in WSL. New Ubuntu images enable it; make sure.
if ! grep -qs '^systemd=true' /etc/wsl.conf; then
  printf '[boot]\nsystemd=true\n' | sudo tee -a /etc/wsl.conf >/dev/null
  echo "Enabled systemd in /etc/wsl.conf. In Windows run:  wsl --shutdown  then reopen Ubuntu and re-run this script."
  exit 0
fi

sudo apt-get update
sudo apt-get install -y ca-certificates curl
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
sudo chmod a+r /etc/apt/keyrings/docker.asc

codename="$(. /etc/os-release && echo "${UBUNTU_CODENAME:-$VERSION_CODENAME}")"
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu ${codename} stable" \
  | sudo tee /etc/apt/sources.list.d/docker.list >/dev/null

sudo apt-get update
sudo apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
sudo systemctl enable --now docker
sudo usermod -aG docker "$USER"

sudo docker run --rm hello-world
echo
echo "Done. Close and reopen the Ubuntu terminal (or run: newgrp docker) so 'docker' works without sudo."
