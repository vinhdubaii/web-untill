'use strict';

const $ = (id) => document.getElementById(id);
const stage = $('stage');

function size(bytes) {
  if (bytes < 1024) return bytes + ' byte';
  const units = ['byte', 'KB', 'MB', 'GB', 'TB'];
  let v = bytes, u = 0;
  while (v >= 1024 && u < units.length - 1) { v /= 1024; u++; }
  return (v < 10 ? v.toFixed(1) : String(Math.round(v))).replace('.', ',') + ' ' + units[u];
}

function message(title, text) {
  stage.className = 'stage';
  const box = document.createElement('div');
  box.className = 'message';
  const b = document.createElement('b');
  b.textContent = title;
  box.append(b, text);
  stage.replaceChildren(box);
}

function showImage(info) {
  stage.className = 'stage pic';
  const img = new Image();
  img.alt = info.name;
  img.draggable = false;
  img.addEventListener('load', () => {
    $('meta').textContent = `${img.naturalWidth} × ${img.naturalHeight} · ${size(info.size)}`;
    if (/\.(png|gif|webp|svg|ico|avif)$/i.test(info.name)) stage.classList.add('checker');
  });
  img.addEventListener('error', () => message('Không hiển thị được ảnh này', 'Tệp có thể bị hỏng hoặc dùng định dạng web-untill chưa hỗ trợ.'));
  img.addEventListener('click', () => stage.classList.toggle('full'));
  img.src = info.url;
  stage.replaceChildren(img);
}

function showVideo(info) {
  const video = document.createElement('video');
  video.controls = true;
  video.preload = 'metadata';
  video.addEventListener('error', () => message('Không phát được video này', 'Codec của tệp chưa được hỗ trợ. Dùng nút thư mục ở góc trên bên phải để mở vị trí của tệp.'));
  video.addEventListener('loadedmetadata', () => { $('meta').textContent = `${video.videoWidth} × ${video.videoHeight} · ${size(info.size)}`; });
  video.src = info.url;
  stage.className = 'stage';
  stage.replaceChildren(video);
  video.focus();
}

function showAudio(info) {
  stage.className = 'stage';
  const box = document.createElement('div');
  box.className = 'sound';
  const disc = document.createElement('div');
  disc.className = 'disc';
  disc.innerHTML = '<svg width="56" height="56" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><path d="M9 18V5l11-2v13"/><circle cx="6" cy="18" r="3"/><circle cx="17" cy="16" r="3"/></svg>';
  const title = document.createElement('div');
  title.className = 'title';
  title.textContent = info.name;
  const audio = document.createElement('audio');
  audio.controls = true;
  audio.src = info.url;
  audio.addEventListener('error', () => message('Không phát được âm thanh này', 'Codec của tệp chưa được hỗ trợ.'));
  box.append(disc, title, audio);
  stage.replaceChildren(box);
  $('meta').textContent = size(info.size);
}

function showPdf(info) {
  stage.className = 'stage';
  const frame = document.createElement('iframe');
  frame.className = 'pdf';
  frame.title = info.name;
  frame.src = info.url;
  stage.replaceChildren(frame);
  $('meta').textContent = size(info.size);
}

async function showText(info) {
  if (info.tooBig) { message('Tệp quá lớn để xem', `Tệp ${size(info.size)}; web-untill chỉ mở văn bản tới 5 MB.`); return; }
  stage.className = 'stage text';
  try {
    const response = await fetch(info.url);
    if (!response.ok) throw new Error('bad status');
    const text = await response.text();
    const pre = document.createElement('pre');
    pre.textContent = text; // text, never markup
    stage.replaceChildren(pre);
    const lines = text.length ? text.split('\n').length : 0;
    $('meta').textContent = `${lines.toLocaleString('vi-VN')} dòng · ${size(info.size)}`;
    window.addEventListener('keydown', (e) => {
      if (e.key.toLowerCase() === 'w' && e.altKey) { stage.classList.toggle('wrap'); e.preventDefault(); }
    });
  } catch (e) {
    message('Không đọc được tệp', 'Tệp có thể đã bị di chuyển hoặc xóa.');
  }
}

async function start() {
  app.dragRegion($('bar'));
  $('explorer').addEventListener('click', () => app.call('viewer.explorer').catch(() => {}));
  let info;
  try {
    info = await app.call('viewer.info');
  } catch (e) {
    message('Không kết nối được với web-untill', 'Đóng cửa sổ này rồi mở lại.');
    return;
  }
  $('name').textContent = info.name;
  document.title = info.name;
  switch (info.kind) {
    case 'image': showImage(info); break;
    case 'video': showVideo(info); break;
    case 'audio': showAudio(info); break;
    case 'pdf': showPdf(info); break;
    case 'text': await showText(info); break;
    default: message('Không xem được tệp này', 'Loại tệp này chưa được hỗ trợ.');
  }
}

start();
