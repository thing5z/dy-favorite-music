chrome.action.onClicked.addListener(() => chrome.windows.create({
  url: "https://www.douyin.com/user/self?from_tab_name=main&showSubTab=music&showTab=favorite_collection#dy-favorite-music",
  type: "popup", width: 1040, height: 760
}));
