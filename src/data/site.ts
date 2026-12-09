export const privacyOnly = import.meta.env.PUBLIC_PRIVACY_ONLY === "1";

export const site = {
  name: "Downloads",
  description: "Browse and manage your downloads from PowerToys Command Palette.",
  repository: "https://github.com/jiripolasek/DownloadsExtension",
  storeProductId: "9NQVLBN0CJNC",
  author: "https://jiripolasek.com",
  authorGitHub: "https://github.com/jiripolasek",
  supportEmail: "support@jiripolasek.com",
};

export function withBase(path = "") {
  return `${import.meta.env.BASE_URL.replace(/\/?$/, "/")}${path}`;
}
