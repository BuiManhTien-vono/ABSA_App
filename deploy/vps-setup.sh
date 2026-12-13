#!/usr/bin/env bash
# =============================================================================
# HIGEN-ABSA Ubuntu 22.04 VPS Bootstrap Script (3 Core / 4 GB RAM / 30 GB SSD)
# Chạy 1 lần khi khởi tạo VPS mới:
#   bash deploy/vps-setup.sh
# =============================================================================
set -euo pipefail

echo "[1/5] Tao Swap 4GB de tranh OOM khi build .NET / React & load ONNX..."
if ! swapon --show | grep -q "/swapfile"; then
  fallocate -l 4G /swapfile || dd if=/dev/zero of=/swapfile bs=1M count=4096
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  grep -q "/swapfile" /etc/fstab || echo "/swapfile none swap sw 0 0" >> /etc/fstab
  sysctl vm.swappiness=20
  grep -q "vm.swappiness" /etc/sysctl.conf || echo "vm.swappiness=20" >> /etc/sysctl.conf
else
  echo "  -> Swap da ton tai."
fi

echo "[2/5] Cap nhat he thong & cai dat goi tien ich..."
export DEBIAN_FRONTEND=noninteractive
apt-get update -y
apt-get install -y ca-certificates curl gnupg lsb-release git ufw fail2ban

echo "[3/5] Cai dat Docker Engine & Docker Compose plugin..."
if ! command -v docker >/dev/null 2>&1; then
  install -m 0755 -d /etc/apt/keyrings
  curl -fsSL https://download.docker.com/linux/ubuntu/gpg | gpg --dearmor -o /etc/apt/keyrings/docker.gpg
  chmod a+r /etc/apt/keyrings/docker.gpg
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo "$VERSION_CODENAME") stable" \
    > /etc/apt/sources.list.d/docker.list
  apt-get update -y
  apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
  systemctl enable --now docker
else
  echo "  -> Docker da duoc cai: $(docker --version)"
fi

echo "[4/5] Cau hinh tuong lua UFW (chi mo 22/SSH, 80/HTTP, 443/HTTPS)..."
ufw default deny incoming
ufw default allow outgoing
ufw allow 22/tcp
ufw allow 80/tcp
ufw allow 443/tcp
ufw --force enable
systemctl enable --now fail2ban

echo "[5/5] Kiem tra tai nguyen he thong:"
free -h
df -h /
docker --version
docker compose version
echo "[OK] Hoan tat cai dat VPS!"
